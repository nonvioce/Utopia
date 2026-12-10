# 内容表参考

> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。
> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。
> 契约版本：1.0.0。
> 每张表一个 JSON 文件：表文件顶层是数组，单例文件顶层是对象；文件名见 `ContentFiles`。
> JSON 键名 = 属性名的 snake_case（`RarityWeightBp` → `rarity_weight_bp`）；封闭集合用枚举，JSON 里写字符串（见各枚举的「JSON 名」）。
> 「默认值」列是 JSON 省略该键时取到的值；位置记录里没有默认值的键标「必填」。

## 文件一览

| 文件 | 内容表 | 行类型 | 说明 |
|---|---|---|---|
| `—` | `SchemaVersion` | `Int32` | 内容格式版本。 |
| `—` | `Fingerprint` | `ContentFingerprint` | 内容指纹（全部表 id 的整体哈希）。 |
| `time.json` | `Time` | [`TimeDef`](#timedef) | 时间与日历参数（[`ContentFiles.Time`](content.md#contentfiles)）。 |
| `calendar.json` | `Calendar` | [`CalendarDef`](#calendardef) | 季节与小时天气表（[`ContentFiles.Calendar`](content.md#contentfiles)）。 |
| `constants.json` | `Constants` | [`ConstantsDef`](#constantsdef) | 全局常量（[`ContentFiles.Constants`](content.md#contentfiles)）。 |
| `tuning.json` | `Tuning` | [`TuningDef`](#tuningdef) | 调参常量（[`ContentFiles.Tuning`](content.md#contentfiles)）。 |
| `map.json` | `Map` | [`MapDef`](#mapdef) | 地图布局（[`ContentFiles.Map`](content.md#contentfiles)）。 |
| `new_game.json` | `NewGame` | [`NewGameDef`](#newgamedef) | 新档配置（[`ContentFiles.NewGame`](content.md#contentfiles)）。 |
| `tourism.json` | `Tourism` | [`TourismDef`](#tourismdef) | 观光参数（[`ContentFiles.Tourism`](content.md#contentfiles)）。 |
| `skill_shop.json` | `SkillShop` | [`SkillShopDef`](#skillshopdef) | 技能商店配置（[`ContentFiles.SkillShop`](content.md#contentfiles)）。 |
| `crops.json` | `Crops` | [`CropDef`](#cropdef) | 作物（[`ContentFiles.Crops`](content.md#contentfiles)）。 |
| `skills.json` | `Skills` | [`SkillDef`](#skilldef) | 技能（[`ContentFiles.Skills`](content.md#contentfiles)）。 |
| `weathers.json` | `Weathers` | [`WeatherDef`](#weatherdef) | 天气（[`ContentFiles.Weathers`](content.md#contentfiles)）。 |
| `buildings.json` | `Buildings` | [`BuildingDef`](#buildingdef) | 建筑（[`ContentFiles.Buildings`](content.md#contentfiles)）。 |
| `combinations.json` | `Combinations` | [`CombinationDef`](#combinationdef) | 建筑组合（[`ContentFiles.Combinations`](content.md#contentfiles)）。 |
| `combination_recipes.json` | `CombinationRecipes` | [`CombinationRecipeDef`](#combinationrecipedef) | 组合配方（[`ContentFiles.CombinationRecipes`](content.md#contentfiles)）。 |
| `factory_recipes.json` | `FactoryRecipes` | [`FactoryRecipeDef`](#factoryrecipedef) | 加工配方（[`ContentFiles.FactoryRecipes`](content.md#contentfiles)）。 |
| `workers.json` | `Workers` | [`WorkerDef`](#workerdef) | 工人模板（[`ContentFiles.Workers`](content.md#contentfiles)）。 |
| `equipment.json` | `Equipment` | [`EquipmentDef`](#equipmentdef) | 工人装备（[`ContentFiles.Equipment`](content.md#contentfiles)）。 |
| `items.json` | `Items` | [`ItemDef`](#itemdef) | 道具（[`ContentFiles.Items`](content.md#contentfiles)）。 |
| `lunch.json` | `Lunches` | [`LunchDef`](#lunchdef) | 午饭菜单（[`ContentFiles.Lunches`](content.md#contentfiles)）。 |
| `animals.json` | `Animals` | [`AnimalDef`](#animaldef) | 动物（[`ContentFiles.Animals`](content.md#contentfiles)）。 |
| `gathering.json` | `GatheringNodes` | [`GatheringNodeDef`](#gatheringnodedef) | 采集点（[`ContentFiles.Gathering`](content.md#contentfiles)）。 |
| `land.json` | `LandParcels` | [`LandParcelDef`](#landparceldef) | 待售土地（[`ContentFiles.Land`](content.md#contentfiles)）。 |
| `vehicles.json` | `Vehicles` | [`VehicleDef`](#vehicledef) | 车辆（[`ContentFiles.Vehicles`](content.md#contentfiles)）。 |
| `licenses.json` | `Licenses` | [`LicenseDef`](#licensedef) | 执照（[`ContentFiles.Licenses`](content.md#contentfiles)）。 |
| `research.json` | `Research` | [`ResearchDef`](#researchdef) | 研究（[`ContentFiles.Research`](content.md#contentfiles)）。 |
| `requests.json` | `Requests` | [`RequestDef`](#requestdef) | 委托（[`ContentFiles.Requests`](content.md#contentfiles)）。 |
| `customers.json` | `Customers` | [`CustomerDef`](#customerdef) | 顾客（[`ContentFiles.Customers`](content.md#contentfiles)）。 |
| `rivals.json` | `Rivals` | [`RivalDef`](#rivaldef) | 排名对手（[`ContentFiles.Rivals`](content.md#contentfiles)）。 |
| `contests.json` | `Contests` | [`ContestDef`](#contestdef) | 评鉴（[`ContentFiles.Contests`](content.md#contentfiles)）。 |
| `ranking_farms.json` | `RankingFarms` | [`RankingFarmDef`](#rankingfarmdef) | 农场榜（[`ContentFiles.RankingFarms`](content.md#contentfiles)）。 |
| `ranking_crops.json` | `RankingCrops` | [`RankingCropDef`](#rankingcropdef) | 作物产量榜（[`ContentFiles.RankingCrops`](content.md#contentfiles)）。 |
| `pests.json` | `Pests` | [`PestDef`](#pestdef) | 害虫（[`ContentFiles.Pests`](content.md#contentfiles)）。 |
| `events.json` | `Events` | [`EventDef`](#eventdef) | 月度事件（[`ContentFiles.Events`](content.md#contentfiles)）。 |
| `stories.json` | `Stories` | [`StoryDef`](#storydef) | 剧情（[`ContentFiles.Stories`](content.md#contentfiles)）。 |
| `delayed_events.json` | `DelayedEvents` | [`DelayedEventDef`](#delayedeventdef) | 延迟事件（[`ContentFiles.DelayedEvents`](content.md#contentfiles)）。 |
| `event_log.json` | `EventLogs` | [`EventLogDef`](#eventlogdef) | 事件日志模板（[`ContentFiles.EventLog`](content.md#contentfiles)）。 |
| `bibles.json` | `Bibles` | [`BibleDef`](#bibledef) | 图鉴条目（[`ContentFiles.Bibles`](content.md#contentfiles)）。 |
| `investments.json` | `Investments` | [`InvestmentDef`](#investmentdef) | 投资（[`ContentFiles.Investments`](content.md#contentfiles)）。 |
| `places.json` | `Places` | [`PlaceDef`](#placedef) | 场所（[`ContentFiles.Places`](content.md#contentfiles)）。 |
| `tours.json` | `Tours` | [`TourDef`](#tourdef) | 观光点（[`ContentFiles.Tours`](content.md#contentfiles)）。 |
| `characters.json` | `Characters` | [`CharacterDef`](#characterdef) | 角色（[`ContentFiles.Characters`](content.md#contentfiles)）。 |
| `chip_models.json` | `ChipModels` | [`ChipModelDef`](#chipmodeldef) | 建筑模型（[`ContentFiles.ChipModels`](content.md#contentfiles)）。 |
| `chip_items.json` | `ChipItems` | [`ChipItemDef`](#chipitemdef) | 建筑内置物件（[`ContentFiles.ChipItems`](content.md#contentfiles)）。 |
| `weather_weeks.json` | `WeatherWeeks` | [`WeatherWeekDef`](#weatherweekdef) | 天气硬表（[`ContentFiles.WeatherWeeks`](content.md#contentfiles)），按「月 × 周」查。 |
| `mod.json（各 mod 合并）` | `Mods` | [`ModInfo`](#modinfo) | 已加载的 mod（按加载顺序）。 |
| `mod.json（各 mod 合并）` | `ModComponents` | [`ModComponentSchema`](#modcomponentschema) | mod 动态组件 schema（按 id 排序）。 |
| `mod.json（各 mod 合并）` | `ModBlueprints` | [`ModBlueprintDef`](#modblueprintdef) | mod 蓝图（按 id 排序）。 |
| `mod.json（各 mod 合并）` | `ModSystems` | [`ModSystemInfo`](#modsysteminfo) | mod 声明式系统（按执行顺序排序）。 |

## 详情

### 时间与日历

#### `TimeDef`

文件：`time.json`

```csharp
public sealed record TimeDef
```

时间与日历参数（`time.json`）。游戏里唯一的逻辑时间是 tick；真实时间只用于换算 tick 数。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `real_ms_per_tick` | `int` | 50 | 一个 tick 对应的真实毫秒数（默认 50，即 20 Hz）。 |
| `game_seconds_per_tick` | `int` | 240 | 一个 tick 推进的游戏秒数（默认 240，只用于显示与文案）。 |
| `ticks_per_day` | `int` | 360 | 一天的 tick 数（默认 360）。必须能被 [`TimeDef.HoursPerDay`](content.md#timedef) 整除。 |
| `weeks_per_month` | `int` | 4 | 一月的周数（默认 4）。一周等于一个 24 小时日循环。 |
| `months_per_year` | `int` | 12 | 一年的月数（默认 12）。季节按 `month * 4 / months_per_year` 映射到春夏秋冬。 |
| `hours_per_day` | `int` | 24 | 一天的小时数（默认 24）。 |
| `night_start_hour` | `int` | 20 | 夜晚开始小时（只供表现层使用）。 |
| `night_end_hour` | `int` | 6 | 夜晚结束小时（只供表现层使用）。 |
| `speed_multipliers` | `IReadOnlyList<int>` | [1, 2, 4] | 可用的加速倍率（默认 1、2、4）；必须包含 1。 |

#### `CalendarDef`

文件：`calendar.json`

```csharp
public sealed record CalendarDef
```

季节与小时天气表（`calendar.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `seasons` | `IReadOnlyList<SeasonDef>` | [] | 季节表，固定 4 项，顺序为春夏秋冬。 |
| `hourly_weather` | `IReadOnlyList<string>` | [] | 小时天气表：第 i 项是当天第 i 小时的天气 id。 只在没有「月 × 周」天气硬表时使用；长度必须等于 [`TimeDef.HoursPerDay`](content.md#timedef)。 |

#### `SeasonDef`

```csharp
public sealed record SeasonDef(string Id, string Name, int WaterOffsetPoints);
```

一个季节。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | 季节 id。 |
| `name` | `string` | 必填 | 显示名。 |
| `water_offset_points` | `int` | 必填 | 每次水分结算额外增加的水分（点值）。 |

#### `WaterMode`

水分结算模式。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Hourly` | 0 | `hourly` | 每 `water_settle_ticks` 个 tick 结算一次。 |
| `Daily` | 1 | `daily` | 只在每天的第一个 tick 结算一次。 |

### 全局常量

#### `ConstantsDef`

文件：`constants.json`

```csharp
public sealed record ConstantsDef
```

全局常量（`constants.json`）。只放「一局里不变、但设计师会调」的数值；
各系统的调参常量在 [`TuningDef`](content.md#tuningdef)。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `base_housing` | `int` | 2 | 基础住房容量（默认 2）。 |
| `till_cost` | `long` | 20 | 复耕一块撂荒地块的费用（默认 20）。 |
| `road_cost` | `long` | 10 | 铺一段路的费用（默认 10）。 |
| `road_removal_cost` | `long` | 0 | 拆一段路的费用（默认 0；原实现取自道路模型的数据）。 |
| `quality_price_bp` | `IReadOnlyList<int>` | [10000, 10500, 11000, 12000, 13500] | 品质 0..4 的售价倍率（万分比），必须 5 项且第 0 项为 10000。 |
| `initial_water` | `int` | 0 | 新播种作物的初始水分。 |
| `water_min` | `int` | 0 | 作物水分下限。 |
| `water_max` | `int` | 0 | 作物水分上限。 |
| `water_bonus_bp` | `int` | 0 | 浇水窗口内的生长倍率（万分比，必须大于 0）。 |
| `water_window_ticks` | `int` | 0 | 浇水窗口时长（tick）。 |
| `water_mode` | `WaterMode` | "hourly" | 水分结算模式。 |
| `water_settle_ticks` | `int` | 72000 | 两次水分结算之间的 tick 数（默认 72000，相当于默认时间参数下的现实 1 小时）。 只在 [`WaterMode.Hourly`](content.md#watermode) 下使用。 |
| `dry_death_ticks` | `int` | 0 | 连续干旱多少 tick 后作物死亡。 |
| `flood_death_ticks` | `int` | 0 | 连续涝害多少 tick 后作物死亡。 |
| `offline_threshold_ms` | `long` | 300000 | 挂机阈值（真实毫秒，默认 5 分钟）：一次 [`ISimulation.Update`](api.md#isimulation) 累积的未消化时间 达到它时改为挂机结算。 |
| `offline_cap_ticks` | `long` | 576000 | 挂机结算最多折算的 tick 数（默认 576000，相当于默认时间参数下的现实 8 小时）。 |
| `clock_rollback_tolerance_ms` | `long` | 300000 | 宿主时钟回拨容忍度（真实毫秒，默认 5 分钟）：回拨不超过它时本次不推进。 |

### 调参常量

#### `TuningDef`

文件：`tuning.json`

```csharp
public sealed record TuningDef
```

调参常量（`tuning.json`）：原实现里硬编码在代码中的可调参数，全部搬到这里。

这里只放数值与开关；公式形状、哈希种子、邻居顺序、平局规则等影响确定性的部分不进数据。
每个分组都有默认值，整份 `tuning.json` 可以只写要改的项。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `worker` | `WorkerTuning` | WorkerTuning { StaminaDrainTicks = 10, RestTicks = 5, RestDivisor = 50, PowerMax = 999, StepsPerTick = 1, RoadStepBonus = 1, WeatherMinPercent = 1, WalkRange = 5, PullTierLow = 30, PullTierMid = 100, PullTierHigh = 500, PullLowValue = 2, PullHighMultiple = 5, CarryRollPercent = 10, CarryRollMax = 2, LunchGateDivisor = 10, LunchRollRange = 100, LunchMenuWeights = <>z__ReadOnlyArray`1[System.Int32], SatisfactionMax = 100 } | 工人：体力、休息、移动、午饭与牵引力。 |
| `vehicle` | `VehicleTuning` | VehicleTuning { MaxStepsPerTick = 4, MinStepsPerTick = 1, SpeedCreditBp = 10000 } | 车辆：移动与载重。 |
| `visitor` | `VisitorTuning` | VisitorTuning { SatisfactionBase = 50, SatisfactionAppealDivisor = 5, SatisfactionBuildingWeight = 2, SatisfactionPlaceDivisor = 2, SatisfactionCap = 100 } | 游客：满意度。 |
| `ranking` | `RankingTuning` | RankingTuning { BuildingValue = 50, BibleValue = 10, ResearchValue = 20, RankLimit = 999, TopCount = 10, CropRankLimit = 100, CropRankSpan = 90, FarmBonusFloorGold = 20000, FarmBonusFloorResearch = 3, FarmBonusStep = 20000, FarmMilestones = <>z__ReadOnlyArray`1[System.Int32], CropBonusTiers = <>z__ReadOnlyArray`1[System.Int32] } | 排行榜：估值、奖励档位与名次上限。 |
| `combination` | `CombinationTuning` | CombinationTuning { MinAddPercent = 1, WaterCap = 200, ElementCap = 50, GroundPowerCap = 999, PopularCap = 999, AppealCap = 999, TasteCap = 999, InputsRequired = 2, MinQuality = 4 } | 建筑组合：加成封顶与判定。 |
| `skill` | `SkillTuning` | SkillTuning { GrowBpCap = 990000, YieldFlatCap = 999, YieldBpCap = 90000, SellBpCap = 90000, WaterWindowBpCap = 90000, ExtraPlotsCap = 32, HarvestMinUnits = 1 } | 技能：各项效果的封顶。 |
| `item_bonus` | `ItemBonusTuning` | ItemBonusTuning { TasteCap = 999, PriceCap = 99999, QuantityCap = 999, DecayHoldTicks = 20, DecayRemoveTicks = 40, DecayStepDivisor = 5, WorkTicksPerPoint = 20 } | 道具加成：封顶与衰减。 |
| `pest` | `PestTuning` | PestTuning { GrowthBpCap = 10000, QualityPenaltyCap = 4, ChanceBpCap = 10000, DefaultSpawnHour = 6 } | 害虫：判定与惩罚的封顶。 |
| `event_log` | `EventLogTuning` | EventLogTuning { MaxEntries = 20, TextPlaceholder = {0} } | 事件日志：保留条数与占位符。 |
| `contest` | `ContestTuning` | ContestTuning { PrizeRank1Bp = 10000, PrizeOtherBp = 0, PlayerRandomElement = 3, PlayerRandomTaste = 10, RivalRandomElement = 3, RivalRandomTaste = 20, RivalEqualPenalty = -1, TasteClamp = 999, RivalCountMax = 64 } | 评鉴：奖金比例与对手分数的随机量。 |
| `character` | `CharacterTuning` | CharacterTuning { SatisfactionMax = 100, SatisfactionLevelCap = 99, GainProbabilityDenominator = 3, AppealClamp = 999, LikeCropMultiplier = 2 } | 角色：满足度与到访加成。 |
| `yield` | `YieldTuning` | YieldTuning { QuantityCap = 999, GroundPowerBaseline = 20, SeasonBonusCapPercent = 100, SeasonBonusMinUnits = 2, ConnectBonusPercent = 5, LargeBlockPercentPerSide = 5, LargeBlockMinUnits = 2, LargeBlockMaxSide = 9, HousakuBonusMinUnits = 5, HousakuCutPercent = 50, HousakuCutMinUnits = 2, HarvestMinUnits = 1 } | 产量：各地块与连片加成。 |
| `quality` | `QualityTuning` | QualityTuning { MaxGrade = 4, StressCap = 2 } | 品质：等级上限与胁迫封顶。 |
| `price` | `PriceTuning` | PriceTuning { Cap = 99999, TasteValueClamp = 100 } | 售价：钳制。 |
| `delivery` | `DeliveryTuning` | DeliveryTuning { OrdersPerDay = 1, ExpireDays = 1, TasteStrengthDivisor = 100 } | 交货：订单节奏与口味溢价。 |
| `investment` | `InvestmentTuning` | InvestmentTuning { CostUpCountCap = 50, PayoutMonthCap = 1200, VolatilityBpCap = 10000, CostUpRatioMax = 1000 } | 投资：加价与结算上限。 |
| `tour` | `TourTuning` | TourTuning { RebuildBuildingScore = 5, RebuildComboScore = 10, RebuildCharacterDivisor = 10, ScoreCap = 999, ComponentCap = 50, TotalCap = 100, PopularBaseFallback = 1, DropRollRange = 100 } | 观光：评分与掉落。 |
| `animal` | `AnimalTuning` | AnimalTuning { MaxCatchUp = 100 } | 畜牧：补产上限。 |
| `gather` | `GatherTuning` | GatherTuning { UnitsPerGather = 1 } | 采集：单次产出。 |
| `factory` | `FactoryTuning` | FactoryTuning { ElementCap = 99999, ElementClamp = 100, NeedGrowthPercent = 10 } | 加工：元素与成品品质。 |
| `land` | `LandTuning` | LandTuning { FertilityBp = 10000, BuildRefundPercent = 50, LargeBlockPercentMax = 40 } | 土地：肥力与拆除退款。 |
| `path` | `PathTuning` | PathTuning { OrthogonalCost = 10, DiagonalCost = 14, NoCornerCut = True } | 寻路：步代价与穿角规则。 |
| `offline` | `OfflineTuning` | OfflineTuning { MaxTicksPerUpdate = 600 } | 在线推进：单次 [`ISimulation.Update`](api.md#isimulation) 的 tick 上限。 |

#### `WorkerTuning`

```csharp
public sealed record WorkerTuning
```

工人调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `stamina_drain_ticks` | `int` | 10 | 干活时每多少 tick 扣 1 点体力。 |
| `rest_ticks` | `int` | 5 | 休息时每多少 tick 恢复一次体力。 |
| `rest_divisor` | `int` | 50 | 每次休息恢复「体力上限 / 本值」（至少 1 点）。 |
| `power_max` | `int` | 999 | 力量与脑力的上限（所有按力量缩短工量的公式都以它为满值）。 |
| `steps_per_tick` | `int` | 1 | 每 tick 基础移动格数。 |
| `road_step_bonus` | `int` | 1 | 站在道路上时额外的移动格数。 |
| `weather_min_percent` | `int` | 1 | 天气对工人打理效率的最低百分比（防止零速卡死）。 |
| `walk_range` | `int` | 5 | 工人一次派工的最大直线距离（格）。 |
| `pull_tier_low` | `int` | 30 | 牵引力第一档上限：力量低于它时牵引力固定为 [`WorkerTuning.PullLowValue`](content.md#workertuning)。 |
| `pull_tier_mid` | `int` | 100 | 牵引力第二档上限：力量低于它时牵引力 = 力量 / 10。 |
| `pull_tier_high` | `int` | 500 | 牵引力第三档上限：力量低于它时牵引力 = 力量 × 99 / 999，向下取整到「力量 / 100 + 1」的倍数。 |
| `pull_low_value` | `int` | 2 | 第一档的固定牵引力。 |
| `pull_high_multiple` | `int` | 5 | 最高档牵引力向下取整到的倍数。 |
| `carry_roll_percent` | `int` | 10 | 搬运折算：每级滚动扣减的百分比（牵引力 ×（100 − 级别 × 本值）/ 100）。 |
| `carry_roll_max` | `int` | 2 | 搬运折算的最大级别（0..本值）。 |
| `lunch_gate_divisor` | `int` | 10 | 午饭属性效果触发门：掷点小于「本值」才触发。 |
| `lunch_roll_range` | `int` | 100 | 午饭属性分支的掷点范围（0..本值-1）。 |
| `lunch_menu_weights` | `IReadOnlyList<int>` | [1, 2, 2, 3] | 午饭菜单评分权重：体力、力量、脑力、满意度。 |
| `satisfaction_max` | `int` | 100 | 工人满意度上限。 |

#### `VehicleTuning`

```csharp
public sealed record VehicleTuning
```

车辆调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `max_steps_per_tick` | `int` | 4 | 单 tick 最多移动的格数。 |
| `min_steps_per_tick` | `int` | 1 | 单 tick 至少移动的格数（速度再慢也走 1 格）。 |
| `speed_credit_bp` | `int` | 10000 | 速度累进的基数（万分比）：每 tick 累加车辆的速度值，累满本值走 1 格。 |

#### `VisitorTuning`

```csharp
public sealed record VisitorTuning
```

游客调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `satisfaction_base` | `int` | 50 | 当日满意度基准。 |
| `satisfaction_appeal_divisor` | `int` | 5 | 观光吸引力除以本值后计入满意度。 |
| `satisfaction_building_weight` | `int` | 2 | 每栋建筑计入满意度的点数。 |
| `satisfaction_place_divisor` | `int` | 2 | 场所满意度除以本值后计入满意度。 |
| `satisfaction_cap` | `int` | 100 | 满意度上限。 |

#### `RankingTuning`

```csharp
public sealed record RankingTuning
```

排行榜调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `building_value` | `long` | 50 | 每栋建筑计入农场价值分的分数。 |
| `bible_value` | `long` | 10 | 每条图鉴计入农场价值分的分数。 |
| `research_value` | `long` | 20 | 每项研究计入农场价值分的分数。 |
| `rank_limit` | `int` | 999 | 农场榜名次上限（超出视为未上榜）。 |
| `top_count` | `int` | 10 | 榜单展示的前 N 名。 |
| `crop_rank_limit` | `int` | 100 | 作物产量榜名次上限。 |
| `crop_rank_span` | `int` | 90 | 作物产量榜 11..上限 名之间的线性插值档数。 |
| `farm_bonus_floor_gold` | `long` | 20000 | 农场榜金币档奖励的下限。 |
| `farm_bonus_floor_research` | `long` | 3 | 农场榜研究点档奖励的下限。 |
| `farm_bonus_step` | `long` | 20000 | 农场榜金币档奖励的取整粒度。 |
| `farm_milestones` | `IReadOnlyList<int>` | [1, 2, 3, 10, 50, 100, 300] | 农场榜里程碑名次（升序）。 |
| `crop_bonus_tiers` | `IReadOnlyList<int>` | [1, 10, 30] | 作物产量榜的奖励档位（升序）。 |

#### `CombinationTuning`

```csharp
public sealed record CombinationTuning
```

建筑组合调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `min_add_percent` | `int` | 1 | 正加成不足本值时按本值计（百分比）。 |
| `water_cap` | `int` | 200 | 水分加成封顶（点值）。 |
| `element_cap` | `int` | 50 | 单维元素加成封顶（点值）。 |
| `ground_power_cap` | `int` | 999 | 地力加成封顶。 |
| `popular_cap` | `int` | 999 | 人气加成封顶。 |
| `appeal_cap` | `int` | 999 | 吸引力加成封顶。 |
| `taste_cap` | `int` | 999 | 口味加成封顶。 |
| `inputs_required` | `int` | 2 | 组合配方要求的原料组数。 |
| `min_quality` | `int` | 4 | 组合消耗原料的最低品质。 |

#### `SkillTuning`

```csharp
public sealed record SkillTuning
```

技能调参：各项效果的封顶。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `grow_bp_cap` | `int` | 990000 | 生长速度加成上限（万分比，默认 99 倍）。 |
| `yield_flat_cap` | `int` | 999 | 每次收获额外单位数上限。 |
| `yield_bp_cap` | `int` | 90000 | 收获产量加成上限（万分比，默认 9 倍）。 |
| `sell_bp_cap` | `int` | 90000 | 售价加成上限（万分比，默认 9 倍）。 |
| `water_window_bp_cap` | `int` | 90000 | 浇水窗口时长加成上限（万分比，默认 9 倍）。 |
| `extra_plots_cap` | `int` | 32 | 额外开垦地块数上限。 |
| `harvest_min_units` | `int` | 1 | 技能生效后每次收获的最低单位数。 |

#### `ItemBonusTuning`

```csharp
public sealed record ItemBonusTuning
```

道具加成调参：封顶与衰减。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `taste_cap` | `int` | 999 | 口味加成上限（点值）。 |
| `price_cap` | `int` | 99999 | 售价加成上限（金额）。 |
| `quantity_cap` | `int` | 999 | 产量加成上限（单位）。 |
| `decay_hold_ticks` | `int` | 20 | 加成生效后保持不变的 tick 数。 |
| `decay_remove_ticks` | `int` | 40 | 加成开始衰减后多少 tick 移除。 |
| `decay_step_divisor` | `int` | 5 | 每 tick 衰减「当前值 / 本值」（不足 1 时按 ±1 计）。 |
| `work_ticks_per_point` | `int` | 20 | 「工量」类道具每点折算的满效率 tick 数（默认 20，即默认时间参数下的现实 1 秒）。 |

#### `PestTuning`

```csharp
public sealed record PestTuning
```

害虫调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `growth_bp_cap` | `int` | 10000 | 虫害生长倍率上限（万分比）。 |
| `quality_penalty_cap` | `int` | 4 | 虫害品质扣减上限（级）。 |
| `chance_bp_cap` | `int` | 10000 | 虫害发生概率上限（万分比）。 |
| `default_spawn_hour` | `int` | 6 | 当天判定出虫害但没有匹配害虫时的发生时刻（小时）。 |

#### `EventLogTuning`

```csharp
public sealed record EventLogTuning
```

事件日志调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `max_entries` | `int` | 20 | 日志保留条数（默认 20；小于 1 时按 1 计）。 |
| `text_placeholder` | `string` | "{0}" | 模板里数值占位符的写法（默认 `{0}`）。 |

#### `ContestTuning`

```csharp
public sealed record ContestTuning
```

评鉴调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `prize_rank1_bp` | `int` | 10000 | 第一名奖金占 `prize_gold` 的比例（万分比）。 |
| `prize_other_bp` | `int` | 0 | 第四名及以后的奖金比例（万分比）。 |
| `player_random_element` | `int` | 3 | 元素型评鉴里玩家分数的随机量。 |
| `player_random_taste` | `int` | 10 | 口味型评鉴里玩家分数的随机量。 |
| `rival_random_element` | `int` | 3 | 元素型评鉴里对手分数的随机量。 |
| `rival_random_taste` | `int` | 20 | 口味型评鉴里对手分数的随机量。 |
| `rival_equal_penalty` | `int` | -1 | 对手与玩家同分时对手的扣分（避免并列）。 |
| `taste_clamp` | `int` | 999 | 口味与元素取值的钳制上限。 |
| `rival_count_max` | `int` | 64 | 电脑参赛者数量上限。 |

#### `CharacterTuning`

```csharp
public sealed record CharacterTuning
```

角色调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `satisfaction_max` | `int` | 100 | 级内满足度进度满值（满则升一级）。 |
| `satisfaction_level_cap` | `int` | 99 | 满足等级上限。 |
| `gain_probability_denominator` | `int` | 3 | 到访时增加满足度的概率分母（默认 3，即 2/3）。 |
| `appeal_clamp` | `int` | 999 | 角色吸引力上限。 |
| `like_crop_multiplier` | `int` | 2 | 附近有同作物建筑时满足度增益的倍率。 |

#### `YieldTuning`

```csharp
public sealed record YieldTuning
```

产量调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `quantity_cap` | `int` | 999 | 最终产量上限（单位）。 |
| `ground_power_baseline` | `int` | 20 | 地力基准：只有超出它的部分才产生加成。 |
| `season_bonus_cap_percent` | `int` | 100 | 当季产量加成百分比上限。 |
| `season_bonus_min_units` | `int` | 2 | 当季产量加成的最低单位数。 |
| `connect_bonus_percent` | `int` | 5 | 同种作物连片每一处连接的产量加成（百分比）。 |
| `large_block_percent_per_side` | `int` | 5 | 大地块每多一格边长的产量加成（百分比）。 |
| `large_block_min_units` | `int` | 2 | 大地块加成的最低单位数。 |
| `large_block_max_side` | `int` | 9 | 大地块边长上限（格）。 |
| `housaku_bonus_min_units` | `int` | 5 | 连作加成的最低单位数（与基础产量取较大者）。 |
| `housaku_cut_percent` | `int` | 50 | 水分失配时的扣产比例（百分比）。 |
| `housaku_cut_min_units` | `int` | 2 | 水分失配扣产的最低单位数。 |
| `harvest_min_units` | `int` | 1 | 每次收获的最低单位数。 |

#### `QualityTuning`

```csharp
public sealed record QualityTuning
```

品质调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `max_grade` | `int` | 4 | 品质等级上限（默认 4，即 0..4 五档）。 |
| `stress_cap` | `int` | 2 | 受干旱或涝害胁迫时能达到的最高品质。 |

#### `PriceTuning`

```csharp
public sealed record PriceTuning
```

售价调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `cap` | `int` | 99999 | 单价与总价的钳制上限（金额）。 |
| `taste_value_clamp` | `int` | 100 | 单维口味与元素取值的钳制上限（点值）。 |

#### `DeliveryTuning`

```csharp
public sealed record DeliveryTuning
```

交货调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `orders_per_day` | `int` | 1 | 每天最多生成几张订单。 |
| `expire_days` | `int` | 1 | 订单在下一个日边界过期。 |
| `taste_strength_divisor` | `int` | 100 | 顾客口味溢价的折算分母（口味强度 / 本值）。 |

#### `InvestmentTuning`

```csharp
public sealed record InvestmentTuning
```

投资调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `cost_up_count_cap` | `int` | 50 | 再入股加价时计入的已入股次数上限。 |
| `payout_month_cap` | `int` | 1200 | 单次结算最多补发的月数。 |
| `volatility_bp_cap` | `int` | 10000 | 分红波动幅度上限（万分比，校验用）。 |
| `cost_up_ratio_max` | `int` | 1000 | 再入股加价比例上限（百分比，校验用）。 |

#### `TourTuning`

```csharp
public sealed record TourTuning
```

观光调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `rebuild_building_score` | `int` | 5 | 没有评分表时每栋建筑计入的分数。 |
| `rebuild_combo_score` | `int` | 10 | 没有评分表时每个生效组合计入的分数。 |
| `rebuild_character_divisor` | `int` | 10 | 没有评分表时角色平均满足度除以本值计入分数。 |
| `score_cap` | `int` | 999 | 观光评分上限。 |
| `component_cap` | `int` | 50 | 人气与吸引力单项上限。 |
| `total_cap` | `int` | 100 | 按评分表算出的总分上限。 |
| `popular_base_fallback` | `int` | 1 | 观光点人气为 0 时按本值计。 |
| `drop_roll_range` | `int` | 100 | 掉落掷点的范围（0..本值-1）。 |

#### `AnimalTuning`

```csharp
public sealed record AnimalTuning
```

畜牧调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `max_catch_up` | `int` | 100 | 单次结算最多补产的次数。 |

#### `GatherTuning`

```csharp
public sealed record GatherTuning
```

采集调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `units_per_gather` | `int` | 1 | 每次采集的产出单位数。 |

#### `FactoryTuning`

```csharp
public sealed record FactoryTuning
```

加工调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `element_cap` | `int` | 99999 | 成品单维元素上限。 |
| `element_clamp` | `int` | 100 | 原料单维元素取值的钳制上限。 |
| `need_growth_percent` | `int` | 10 | 每制造一次，元素需求增加的百分比。 |

#### `LandTuning`

```csharp
public sealed record LandTuning
```

土地调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `fertility_bp` | `int` | 10000 | 新开垦地块的肥力（万分比）。 |
| `build_refund_percent` | `int` | 50 | 拆除工地时退还的建造费比例（百分比）。 |
| `large_block_percent_max` | `int` | 40 | 大地块加成百分比上限（校验用）。 |

#### `PathTuning`

```csharp
public sealed record PathTuning
```

寻路调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `orthogonal_cost` | `int` | 10 | 正交一步的代价。 |
| `diagonal_cost` | `int` | 14 | 对角一步的代价。 |
| `no_corner_cut` | `bool` | true | 对角移动是否要求两侧正交格都可通行（禁穿角）。 |

#### `OfflineTuning`

```csharp
public sealed record OfflineTuning
```

在线推进调参。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `max_ticks_per_update` | `int` | 600 | 一次 [`ISimulation.Update`](api.md#isimulation) 最多推进的 tick 数（默认 600，即默认时间参数下的现实 30 秒）。 超出部分留到下一次调用，不会丢也不会重复。 |

### 地图布局

#### `MapDef`

文件：`map.json`

```csharp
public sealed record MapDef
```

地图布局（`map.json`）。地图上所有「有特殊含义的格」都在这里声明；
其余格是普通草地（可建、可铺路、可通行）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `width` | `int` | 0 | 地图列数。 |
| `height` | `int` | 0 | 地图行数。 |
| `tiles_per_cell` | `int` | 2 | 一格对应的瓦片数（默认 2，即 1 格 = 2×2 张瓦片；只供表现层使用）。 |
| `plots` | `IReadOnlyList<PlotSlotDef>` | [] | 地块槽位（按声明顺序编号，下标即槽位序号）。 |
| `blocks` | `IReadOnlyList<MapBlockDef>` | [] | 预置的不可通行区域（水塘、谷仓）。 |
| `worker_spawn` | `GridPoint` | (0,0) | 工人出生与待命格。 |
| `barn_door` | `GridPoint` | (0,0) | 谷仓卸货格（车辆把货运到这里卸货）。 |
| `garages` | `IReadOnlyList<GridPoint>` | [] | 车库格（按声明顺序分配给买下的车）。 |
| `visitor_gate` | `GridPoint` | (0,0) | 游客入口格。 |
| `visitor_queue` | `IReadOnlyList<GridPoint>` | [] | 游客队列格（第 0 位是队首）；超出长度时排在最后一格。 |
| `initial_roads` | `IReadOnlyList<GridPoint>` | [] | 新档开局自带的道路。 |

#### `PlotUnlock`

地块槽位的解锁方式。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Initial` | 0 | `initial` | 新档开局就有。 |
| `Skill` | 1 | `skill` | 由「额外开垦」类技能解锁。 |
| `Purchase` | 2 | `purchase` | 由购买待售土地解锁。 |

#### `PlotSlotDef`

```csharp
public sealed record PlotSlotDef(int X, int Y, PlotUnlock Unlock);
```

一个地块槽位。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `x` | `int` | 必填 | 列。 |
| `y` | `int` | 必填 | 行。 |
| `unlock` | `PlotUnlock` | 必填 | 解锁方式。 |

#### `MapBlockKind`

预置不可通行区域的类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Water` | 0 | `water` | 水塘：不可通行、不可建、不可铺路。 |
| `Barn` | 1 | `barn` | 谷仓：不可通行、不可建、不可铺路。 |

#### `MapBlockDef`

```csharp
public sealed record MapBlockDef(int X, int Y, int Width, int Height, MapBlockKind Kind);
```

一块预置的不可通行区域（矩形）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `x` | `int` | 必填 | 左上角列。 |
| `y` | `int` | 必填 | 左上角行。 |
| `width` | `int` | 必填 | 宽（格）。 |
| `height` | `int` | 必填 | 高（格）。 |
| `kind` | `MapBlockKind` | 必填 | 区域类型。 |

### 新档配置

#### `NewGameDef`

文件：`new_game.json`

```csharp
public sealed record NewGameDef
```

新档配置（`new_game.json`）：模拟层按它创建新档的初始状态。

初始地块来自 [`MapDef.Plots`](content.md#mapdef) 里 [`PlotUnlock.Initial`](content.md#plotunlock) 类槽位，
初始道路来自 [`MapDef.InitialRoads`](content.md#mapdef)，初始道具来自各道具的 [`ItemDef.Have`](content.md#itemdef)，
默认解锁的执照来自 [`LicenseDef.UnlockedByDefault`](content.md#licensedef)。这张表只放数据里没有的项。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `gold` | `long` | 0 | 初始金币。 |
| `workers` | `IReadOnlyList<string>` | [] | 开局自带的工人模板 id（免费雇用）。 |
| `skills` | `IReadOnlyList<string>` | [] | 开局已拥有的技能 id。 |

### 观光参数

#### `TourismDef`

文件：`tourism.json`

```csharp
public sealed record TourismDef
```

观光参数（`tourism.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `base_visitors` | `int` | 0 | 每月门票结算的基础人数。 |
| `visitors_per_building` | `int` | 0 | 每月门票结算时每栋建筑增加的人数。 |
| `visitors_per_combo` | `int` | 0 | 每月门票结算时每个生效组合增加的人数。 |
| `ticket_price` | `long` | 0 | 每人门票价。 |
| `daily_visitors` | `int` | 2 | 每天开园的基础到访人数（默认 2）。 |
| `daily_visitors_per_building` | `int` | 1 | 每天每栋建筑增加的到访人数（默认 1）。 |
| `daily_visitors_per_combo` | `int` | 1 | 每天每个生效组合增加的到访人数（默认 1）。 |
| `max_daily_visitors` | `int` | 12 | 每天到访人数上限（默认 12）。 |
| `open_hour` | `int` | 9 | 每天开园的小时（默认 9）。 |
| `stay_ticks_min` | `int` | 15 | 游客停留时长下限（tick，默认 15）。 |
| `stay_ticks_max` | `int` | 45 | 游客停留时长上限（tick，默认 45）。 |
| `purchase_chance_bp` | `int` | 6000 | 游客到队首时的购买概率（万分比，默认 6000）。 |
| `retail_markup_bp` | `int` | 3000 | 游客零售加价（万分比，默认 3000）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### 技能商店

#### `SkillShopDef`

文件：`skill_shop.json`

```csharp
public sealed record SkillShopDef
```

技能商店配置（`skill_shop.json`）：货架槽位、自动刷新周期、手动刷新费与稀有度权重。

货架在创建新档时首次上架，之后每 [`SkillShopDef.RefreshTicks`](content.md#skillshopdef) 个 tick 自动重掷一次。
[`BuySkill`](commands.md#buyskill) 买下槽位上的技能，[`RefreshSkillShop`](commands.md#refreshskillshop) 付费立即重掷。

抽取是确定性的：同一份内容、同一个刷新序号得到同一组货架。已拥有的技能不上架，
[`SkillDef.Weight`](content.md#skilldef) 为 0 的技能也不上架；可上架的技能不足槽位数时多余的槽位留空。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `slot_count` | `int` | 3 | 货架槽位数（≥ 1）。 |
| `refresh_ticks` | `long` | 1440 | 自动刷新周期（tick，> 0；默认 1440，即默认时间参数下的一个月）。 |
| `refresh_cost` | `long` | 0 | 手动刷新费用（≥ 0；0 = 免费）。 |
| `rarity_weight_bp` | `IReadOnlyList<int>` | [10000, 4000, 1000] | 稀有度权重（固定 3 项，依次普通 / 稀有 / 传说）：上架权重 = [`SkillDef.Weight`](content.md#skilldef) × 本项 ÷ 10000；0 表示该稀有度不上架。 |

### 作物与天气

#### `CropDef`

文件：`crops.json`

```csharp
public sealed record CropDef
```

作物（`crops.json`）。加工成品也放在这张表里（[`CropDef.Plantable`](content.md#cropdef) = false）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `plantable` | `bool` | true | 是否可播种。 |
| `grow_ticks` | `long` | 0 | 满效率（天气、浇水、技能都不折减）下从播种到成熟所需的 tick 数。 |
| `stage_count` | `int` | 0 | 生长阶段数。 |
| `yield_units` | `int` | 0 | 一次成熟可收获的单位数。 |
| `max_harvests` | `int` | 1 | 一株最多可收获几次（默认 1 = 收完即拔）；连作作物大于 1。 |
| `sell_price` | `long` | 0 | 每单位基础售价（金币）。 |
| `seed_cost` | `long` | 0 | 种子成本（金币）；手动播种与工人播种都扣。 |
| `water_range_min` | `int` | 0 | 适宜水分下限（点值）；低于它累计干旱。 |
| `water_range_max` | `int` | 0 | 适宜水分上限（点值）；高于它累计涝害。 |
| `workload` | `IReadOnlyList<int>` | [] | 每个生长阶段的标准工量（100 = 1 个满效率 tick）。 按 [`CropDef.StageCount`](content.md#cropdef) 取用：短了重复最后一项，长了截断，空表按 40 计。 |
| `min_workload` | `IReadOnlyList<int>` | [] | 每个生长阶段不受力量影响的最低工量；空表表示不启用下限。 |
| `harvest_workload` | `int` | 80 | 收获一次的标准工量（默认 80）。 |
| `harvest_min_workload` | `int` | 20 | 收获工量的下限（默认 20）；力量在两者之间插值。 |
| `elements` | `IReadOnlyList<int>` | [] | 八维元素（0..100），顺序：甜、酸、苦、咸、鲜、爽、香、口感。 用于加工品质与顾客口味强度；空表按全 0 计。 |
| `taste` | `IReadOnlyList<int>` | [] | 四维口味基数（0..999），顺序：鲜味、食感、香气、外观。 用于评鉴计分；空表按全 0 计。 |
| `init_taste` | `IReadOnlyList<int>` | [] | 四维口味初始值；售价加成的口味成长从它起算。空表表示不启用。 |
| `max_taste` | `IReadOnlyList<int>` | [] | 四维口味上限；口味成长占「初始 .. 上限」区间的比例决定加价。空表表示不启用。 |
| `rank_terms` | `IReadOnlyList<int>` | [] | 人气档位门槛：从末尾向前找第一个「口味基数 >= 门槛」的下标即档位；空表恒为 0 档。 |
| `seasons` | `IReadOnlyList<int>` | [] | 可播种季节（0 春 / 1 夏 / 2 秋 / 3 冬）；空表表示全季可种。 |
| `requires_research` | `string` | "" | 解锁该作物所需的研究 id；空表示不需要研究。 |
| `bumper_crop_ratio` | `int` | 0 | 丰收概率分母（原 `housaku_ratio`）：水分适宜时以 1/本值 的概率追加 `max(5, 当前产量)`；0 表示不启用。 |
| `sprite_sheet` | `string` | "" | 作物图集路径（表现层用；模拟层不读取图片）。 |
| `sprite_row` | `int` | -1 | 作物在图集中的行号；-1 表示未配置贴图。 |
| `stage_frames` | `IReadOnlyList<int>` | [] | 每个生长阶段对应的图集列号；空表示未配置贴图。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `WeatherDef`

文件：`weathers.json`

```csharp
public sealed record WeatherDef
```

天气（`weathers.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `grow_bp` | `int` | 10000 | 自然生长倍率（万分比，10000 = 1 倍）。 |
| `water_points` | `int` | 0 | 每次水分结算增加的水分（点值，0..水分上限）。 |
| `rain` | `bool` | false | 是否雨天（表现层用）。 |
| `source_type` | `int` | 0 | 原样透传的类型标记。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `WeatherWeekDef`

文件：`weather_weeks.json`

```csharp
public sealed record WeatherWeekDef
```

天气硬表（`weather_weeks.json`）：按「月 × 周」指定某一周的天气。
没有配置的格子回落到 [`CalendarDef.HourlyWeather`](content.md#calendardef)。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `month` | `int` | 0 | 月序号（0..[`TimeDef.MonthsPerYear`](content.md#timedef)-1）。 |
| `week` | `int` | 0 | 周序号（0..[`TimeDef.WeeksPerMonth`](content.md#timedef)-1）。 |
| `weather` | `string` | "" | 本周的天气 id。 |
| `disaster` | `bool` | false | 是否灾害周。灾害周里本周天气即灾害天气：未成熟的作物全部被清除， 工人打理效率为 0（播种与收获不受影响），已成熟作物保留。 |
| `name` | `string` | "" | 显示名（表现层用）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `BuildingEffect`

建筑效果。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `None` | 0 | `none` | 没有特殊效果。 |
| `AutoWater` | 1 | `auto_water` | 自动浇水：覆盖或 8 邻接的地块在浇水窗口到期时自动续上。 |

### 建筑、组合与配方

#### `BuildingDef`

文件：`buildings.json`

```csharp
public sealed record BuildingDef
```

建筑（`buildings.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `build_cost` | `long` | 0 | 建造费。 |
| `build_ticks` | `int` | 0 | 工期（tick）；0 表示立即建成。 |
| `width_cells` | `int` | 0 | 占地宽（格）。 |
| `height_cells` | `int` | 0 | 占地高（格）。 |
| `housing` | `int` | 0 | 提供的住房容量。 |
| `upkeep` | `long` | 0 | 每月维护费。 |
| `removal` | `long` | 0 | 拆除费（已建成的建筑拆除时扣；工地拆除退一半建造费）。 |
| `effect` | `BuildingEffect` | "none" | 特殊效果。 |
| `move_bonus` | `int` | 0 | 全部已建成建筑提供的每 tick 额外移动格数。 |
| `harvest_bonus_bp` | `int` | 0 | 全部已建成建筑提供的收获量加成（万分比）。 |
| `popular` | `int` | 0 | 人气（封顶 999）。 |
| `appeal` | `int` | 0 | 吸引力（封顶 999）。 |
| `ground_power` | `int` | 0 | 覆盖或 8 邻接地块的地力（封顶 100）。 |
| `season_bonus_percent` | `IReadOnlyList<int>` | [] | 四季的产量加成（百分比，100 = +100%，封顶 100），顺序：春、夏、秋、冬。 |
| `chip_items` | `IReadOnlyList<string>` | [] | 建筑内置物件 id（`chip_items.json`），提供人气与吸引力加成。 |
| `bonus_quantity_percent` | `int` | 0 | 原样透传：原实现的建筑级产量加成（百分比），未接线。 |
| `crop` | `string` | "" | 原样透传：关联作物 id，未接线。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `CombinationDef`

文件：`combinations.json`

```csharp
public sealed record CombinationDef
```

建筑组合（`combinations.json`）：两栋建筑相邻时生效的加成。

百分比类字段以 100 为 1 倍；点值类字段直接累加。每多一对相邻实例就再加一份。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `building_a` | `string` | "" | 组合的第一栋建筑 id。 |
| `building_b` | `string` | "" | 组合的第二栋建筑 id。 |
| `sale_bonus_bp` | `int` | 0 | 全局售价加成（万分比；每条生效组合只计一次）。 |
| `quantity_bonus_percent` | `int` | 0 | 覆盖或 8 邻接地块的产量加成（百分比）。 |
| `price_bonus_percent` | `int` | 0 | 覆盖或 8 邻接地块的售价加成（百分比）。 |
| `taste_bonus_percent` | `IReadOnlyList<int>` | [] | 四维口味加成（百分比），顺序：鲜味、食感、香气、外观。 |
| `season_bonus_percent` | `IReadOnlyList<int>` | [] | 四季产量加成（百分比），顺序：春、夏、秋、冬。 |
| `element_bonus` | `IReadOnlyList<int>` | [] | 八维元素加成（点值，单维封顶 50），顺序同 [`CropDef.Elements`](content.md#cropdef)。 |
| `water_bonus` | `int` | 0 | 水分加成（点值，封顶 200）。 |
| `ground_power_bonus` | `int` | 0 | 地力加成（点值）。 |
| `popular_bonus` | `int` | 0 | 人气加成（点值）。 |
| `appeal_bonus` | `int` | 0 | 吸引力加成（点值）。 |
| `all_season` | `bool` | false | 覆盖或 8 邻接的地块是否全季可种。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `CombinationRecipeDef`

文件：`combination_recipes.json`

```csharp
public sealed record CombinationRecipeDef
```

组合配方（`combination_recipes.json`）：两组作物加金币合成一种成品。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `inputs` | `IReadOnlyList<FactoryInputDef>` | [] | 原料（固定两组）。 |
| `output_crop` | `string` | "" | 成品作物 id。 |
| `output_units` | `int` | 0 | 成品单位数。 |
| `gold_cost` | `long` | 0 | 手续费。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `FactoryRecipeDef`

文件：`factory_recipes.json`

```csharp
public sealed record FactoryRecipeDef
```

加工配方（`factory_recipes.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `building` | `string` | "" | 开工所需的建筑 id（必须已建成）。 |
| `inputs` | `IReadOnlyList<FactoryInputDef>` | [] | 原料。 |
| `output_crop` | `string` | "" | 成品作物 id。 |
| `output_units` | `int` | 0 | 成品单位数。 |
| `duration_ticks` | `int` | 0 | 加工时长（tick）。 |
| `element_weights` | `IReadOnlyList<int>` | [] | 八维元素权重（0..10000），决定成品品质；必须 8 项。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `FactoryInputDef`

```csharp
public sealed record FactoryInputDef(string Crop, int Units);
```

一组原料。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `crop` | `string` | 必填 | 作物 id。 |
| `units` | `int` | 必填 | 单位数。 |

### 工人、装备、道具与午饭

#### `WorkerDef`

文件：`workers.json`

```csharp
public sealed record WorkerDef
```

工人模板（`workers.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `is_robot` | `bool` | false | 是否机器人：机器人不占住房、不领薪、不吃午饭。 |
| `power` | `int` | 0 | 初始力量（0..力量上限）。 |
| `brain` | `int` | 0 | 初始脑力（0..力量上限；原实现没有这个字段，默认为 0）。 |
| `stamina` | `int` | 100 | 体力上限（默认 100）。 |
| `hire_cost` | `long` | 0 | 雇佣费。 |
| `salary` | `long` | 0 | 月薪（机器人忽略）。 |
| `lunch_crop` | `string` | "" | 午饭消耗的作物 id；空表示不吃午饭。 |
| `lunch_units` | `int` | 0 | 午饭消耗的单位数；小于等于 0 时跳过午饭。 |
| `lunch_hour` | `int` | 12 | 每天吃午饭的小时（默认 12）。 |
| `lunch_stamina` | `int` | 0 | 原样透传：午饭回复的体力（原实现未使用）。 |
| `sprite_sheet` | `string` | "" | 工人图集路径（表现层用）。 |
| `sprite_row` | `int` | -1 | 工人在图集中的行号；-1 表示未配置贴图。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `EquipmentDef`

文件：`equipment.json`

```csharp
public sealed record EquipmentDef
```

工人装备（`equipment.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `cost` | `long` | 0 | 购买价。 |
| `work_bonus_bp` | `int` | 0 | 作业工量加成（万分比）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `ItemKind`

道具效果类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Water` | 0 | `water` | 浇水：水分补到上限、刷新浇水窗口、清除干旱计数。 |
| `Work` | 1 | `work` | 工量：给作物追加生长进度。 |
| `Price` | 2 | `price` | 加价：给作物叠加每单位售价加价（收获时冻结进仓库）。 |
| `Quantity` | 3 | `quantity` | 增产：给作物叠加额外产量（收获时结算）。 |

#### `ItemDef`

文件：`items.json`

```csharp
public sealed record ItemDef
```

道具（`items.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `kind` | `ItemKind` | "water" | 效果类型。 |
| `value` | `int` | 0 | 效果数值，含义随 [`ItemDef.Kind`](content.md#itemdef)：浇水时忽略；工量时是工量点数； 加价时是每单位加价金额；增产时是额外单位数。 |
| `price` | `long` | 0 | 购买价。 |
| `have` | `int` | 0 | 新档开局自带的持有数。 |
| `have_max` | `int` | 0 | 持有上限；0 表示不限。 |
| `icon` | `int` | 0 | 图标编号（表现层用）。 |
| `level` | `int` | 0 | 原样透传：等级。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `pattern` | `int` | 0 | 原样透传：图案编号。 |
| `range` | `int` | 0 | 原样透传：作用范围。 |
| `bonus_brain` | `int` | 0 | 原样透传：脑力加成。 |
| `bonus_power` | `int` | 0 | 原样透传：力量加成。 |
| `bonus_stamina` | `int` | 0 | 原样透传：体力加成。 |
| `bonus_crop_price` | `int` | 0 | 原样透传：作物加价。 |
| `bonus_quantity` | `int` | 0 | 原样透传：作物增产。 |
| `bonus_taste` | `IReadOnlyList<int>` | [] | 原样透传：四维口味加成。 |
| `limit_taste` | `IReadOnlyList<int>` | [] | 原样透传：四维口味加成上限。 |
| `limit_brain` | `int` | 0 | 原样透传：脑力加成上限。 |
| `limit_power` | `int` | 0 | 原样透传：力量加成上限。 |
| `limit_stamina` | `int` | 0 | 原样透传：体力加成上限。 |
| `limit_crop_price` | `int` | 0 | 原样透传：作物加价上限。 |
| `limit_quantity` | `int` | 0 | 原样透传：作物增产上限。 |
| `elements` | `IReadOnlyList<int>` | [] | 原样透传：八维元素。 |
| `bonus_elements` | `IReadOnlyList<int>` | [] | 原样透传：八维元素加成。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `LunchDef`

文件：`lunch.json`

```csharp
public sealed record LunchDef
```

午饭菜单（`lunch.json`）。工人每天在模板指定的时刻吃一次：系统从「付得起」的菜单里
按评分（体力 + 力量×2 + 脑力×2 + 满意度×3）选最高分的一份。

属性效果有两套口径，数据二选一：

- 概率口径：[`LunchDef.StaminaRatio`](content.md#lunchdef)、[`LunchDef.PowerRatio`](content.md#lunchdef)、[`LunchDef.StaminaValue`](content.md#lunchdef)、 [`LunchDef.PowerValue`](content.md#lunchdef)、[`LunchDef.BrainValue`](content.md#lunchdef) 任一大于 0 时启用。先过 1/10 的触发门； 触发后掷点，小于 [`LunchDef.StaminaRatio`](content.md#lunchdef) 加 [`LunchDef.StaminaValue`](content.md#lunchdef)， 小于两者之和加 [`LunchDef.PowerValue`](content.md#lunchdef)，否则 [`LunchDef.BrainValue`](content.md#lunchdef) 大于 0 时加脑力。
- 平加口径：上述字段全为 0 时启用，直接加 [`LunchDef.Stamina`](content.md#lunchdef)、[`LunchDef.Power`](content.md#lunchdef)、[`LunchDef.Brain`](content.md#lunchdef)。

体力恢复在两套口径下都按「体力上限 × [`LunchDef.RecoveryRatio`](content.md#lunchdef) / 100」计算（平加口径下为 0 时改用 [`LunchDef.Stamina`](content.md#lunchdef)）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `cost` | `long` | 0 | 金币费用。 |
| `crops` | `IReadOnlyList<string>` | [] | 消耗的作物 id（每种消耗 [`LunchDef.Units`](content.md#lunchdef) 个单位）。 |
| `units` | `int` | 0 | 每种作物消耗的单位数。 |
| `stamina` | `int` | 0 | 平加口径下的体力恢复量。 |
| `power` | `int` | 0 | 平加口径下的力量增加量。 |
| `brain` | `int` | 0 | 平加口径下的脑力增加量。 |
| `satisfaction` | `int` | 0 | 满意度增加量（两套口径都生效）。 |
| `recovery_ratio` | `int` | 0 | 体力恢复比例（百分比，按体力上限计）。 |
| `stamina_ratio` | `int` | 0 | 概率口径：体力档的掷点阈值。 |
| `stamina_value` | `int` | 0 | 概率口径：体力档的收益。 |
| `power_ratio` | `int` | 0 | 概率口径：力量档的掷点阈值。 |
| `power_value` | `int` | 0 | 概率口径：力量档的收益。 |
| `brain_ratio` | `int` | 0 | 原样透传：脑力档阈值（原实现未使用）。 |
| `brain_value` | `int` | 0 | 概率口径：脑力档的收益。 |
| `icon` | `int` | 0 | 图标编号（表现层用）。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### 畜牧、采集、土地与车辆

#### `AnimalDef`

文件：`animals.json`

```csharp
public sealed record AnimalDef
```

动物（`animals.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `buy_cost` | `long` | 0 | 买入价。 |
| `feed_crop` | `string` | "" | 饲料作物 id；空表示不需要喂食。 |
| `feed_units` | `int` | 0 | 每头每次喂食消耗的饲料单位数；喂一次可以多产出一次。 |
| `grow_ticks` | `int` | 0 | 从买入到长成的 tick 数。 |
| `produce_ticks` | `int` | 0 | 两次产出之间的 tick 数。 |
| `product` | `string` | "" | 产物作物 id。 |
| `yield_units` | `int` | 0 | 每次产出的单位数。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `GatheringKind`

采集点类型（原样透传；模拟层不区分）。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Tree` | 0 | `tree` | 树。 |
| `Mountain` | 1 | `mountain` | 山。 |

#### `GatheringNodeDef`

文件：`gathering.json`

```csharp
public sealed record GatheringNodeDef
```

采集点（`gathering.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `kind` | `GatheringKind` | "tree" | 采集点类型（表现层用）。 |
| `crop` | `string` | "" | 采到的作物 id；空表示只拿金币。 |
| `gather_gold` | `long` | 0 | 每次采集的金币。 |
| `max_units` | `int` | 0 | 一轮可采的次数。 |
| `regrow_ticks` | `int` | 0 | 采空后多少 tick 补满；0 表示不再生。 |
| `seasons` | `IReadOnlyList<int>` | [] | 开放的季节；空表示全季开放。 |
| `x` | `int` | 0 | 所在列（表现层用；模拟层不占位、不阻挡寻路）。 |
| `y` | `int` | 0 | 所在行（表现层用；模拟层不占位、不阻挡寻路）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `LandParcelDef`

文件：`land.json`

```csharp
public sealed record LandParcelDef
```

待售土地（`land.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `cost` | `long` | 0 | 地价。 |
| `plot_index` | `int` | 0 | 对应的地块槽位下标（必须是 [`PlotUnlock.Purchase`](content.md#plotunlock) 类槽位）。 |
| `large_block_percent` | `int` | 0 | 这块地的大地块产量加成（百分比）。 |
| `obstacle` | `bool` | false | 槽位上是否压着山石。 |
| `obstacle_name` | `string` | "" | 山石名称（表现层用）。 |
| `clear_cost` | `long` | 0 | 清理山石的费用。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `VehicleDef`

文件：`vehicles.json`

```csharp
public sealed record VehicleDef
```

车辆（`vehicles.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `type` | `string` | "" | 车型标记（原样透传）。 |
| `buy_cost` | `long` | 0 | 购车费。 |
| `capacity` | `int` | 1 | 1 级载重（单位）。 |
| `speed_bp` | `int` | 10000 | 速度（万分比）：每 tick 累加，累满 10000 走 1 格。 |
| `cargo_bp` | `int` | 0 | 由这辆车装运的收获量加成（万分比）。 |
| `upgrade_cost` | `long` | 0 | 升级费用（每级乘以当前等级）。 |
| `upgrade_capacity` | `int` | 0 | 每升一级增加的载重。 |
| `max_level` | `int` | 1 | 最高等级（默认 1，即不可升级）。 |
| `body0` | `int` | 0 | 原样透传：车身外观编号。 |
| `body1` | `int` | 0 | 原样透传：车身外观编号。 |
| `body_opt0` | `int` | 0 | 原样透传：车身外观编号。 |
| `body_opt1` | `int` | 0 | 原样透传：车身外观编号。 |
| `tire` | `int` | 0 | 原样透传：轮胎外观编号。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### 执照、研究、委托、技能、图鉴、投资、场所、观光与角色

#### `LicenseKind`

执照覆盖的内容类别。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Crop` | 0 | `crop` | 作物。 |
| `Building` | 1 | `building` | 建筑。 |
| `Recipe` | 2 | `recipe` | 配方（加工配方与组合配方）。 |

#### `LicenseDef`

文件：`licenses.json`

```csharp
public sealed record LicenseDef
```

执照（`licenses.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `kind` | `LicenseKind` | "crop" | 覆盖的内容类别。 |
| `targets` | `IReadOnlyList<string>` | [] | 放开的对象 id（同一类别下的内容 id）。 |
| `cost` | `long` | 0 | 购买价。 |
| `unlocked_by_default` | `bool` | false | 新档开局是否默认解锁。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `ResearchEffect`

研究效果。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `SellBp` | 0 | `sell_bp` | 全局售价加成（万分比）。 |
| `CropSellBp` | 1 | `crop_sell_bp` | 指定作物的售价加成（万分比）。 |
| `UnlockCrop` | 2 | `unlock_crop` | 解锁指定作物。 |

#### `ResearchDef`

文件：`research.json`

```csharp
public sealed record ResearchDef
```

研究（`research.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `cost` | `long` | 0 | 研究费。 |
| `requires` | `string` | "" | 前置研究 id；空表示没有前置。指向不存在的研究时视为未满足。 |
| `effect` | `ResearchEffect` | "sell_bp" | 效果类型。 |
| `target` | `string` | "" | 目标作物 id（[`ResearchEffect.CropSellBp`](content.md#researcheffect) 与 [`ResearchEffect.UnlockCrop`](content.md#researcheffect) 必填）。 |
| `value` | `int` | 0 | 效果数值（万分比；解锁作物时忽略）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `RequestDef`

文件：`requests.json`

```csharp
public sealed record RequestDef
```

委托（`requests.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `requirements` | `IReadOnlyList<RequestRequirementDef>` | [] | 需求清单。 |
| `months` | `int` | 1 | 接单后的期限（月，默认 1）。 |
| `reward_gold` | `long` | 0 | 交齐后的奖励金币。 |
| `available_at_start` | `bool` | true | 新档开局是否可接。 |
| `available_month` | `int` | 0 | 上架的月序号（开局不可接的委托用它决定何时出现）。 |
| `repeat_months` | `int` | 0 | 完成或过期后隔多少个月可以再接；0 表示不复接。 |
| `comment` | `string` | "" | 说明文本（表现层用）。 |
| `company` | `int` | 0 | 原样透传：委托方编号。 |
| `level` | `int` | 0 | 原样透传：难度等级。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `RequestRequirementDef`

```csharp
public sealed record RequestRequirementDef(string Crop, int Units);
```

委托里的一项需求。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `crop` | `string` | 必填 | 作物 id。 |
| `units` | `int` | 必填 | 需求数量。 |

#### `SkillEffectType`

技能效果类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `GrowBp` | 0 | `grow_bp` | 生长速度加成（万分比）。 |
| `YieldFlat` | 1 | `yield_flat` | 每次收获额外单位数。 |
| `YieldBp` | 2 | `yield_bp` | 收获产量加成（万分比）。 |
| `SellBp` | 3 | `sell_bp` | 售价加成（万分比）。 |
| `WaterWindowBp` | 4 | `water_window_bp` | 浇水窗口时长加成（万分比）。 |
| `AutoWater` | 5 | `auto_water` | 自动浇水（开关，数值忽略）。 |
| `AutoHarvest` | 6 | `auto_harvest` | 自动收获（开关，数值忽略）。 |
| `ExtraPlot` | 7 | `extra_plot` | 额外开垦的地块数。 |
| `ShopWeightBp` | 8 | `shop_weight_bp` | 技能商店权重加成（万分比）。 |

#### `SkillRarity`

技能稀有度。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Common` | 0 | `common` | 普通。 |
| `Rare` | 1 | `rare` | 稀有。 |
| `Legendary` | 2 | `legendary` | 传说。 |

#### `SkillDef`

文件：`skills.json`

```csharp
public sealed record SkillDef
```

技能（`skills.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `price` | `long` | 0 | 购买价。 |
| `weight` | `int` | 0 | 商店抽取权重。 |
| `rarity` | `SkillRarity` | "common" | 稀有度。 |
| `effects` | `IReadOnlyList<SkillEffectDef>` | [] | 效果清单（各项独立累加，开关项取逻辑或）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `SkillEffectDef`

```csharp
public sealed record SkillEffectDef(SkillEffectType Type, int Value);
```

技能的一项效果。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `type` | `SkillEffectType` | 必填 | 效果类型。 |
| `value` | `int` | 必填 | 效果数值；含义随类型，开关型忽略。 |

#### `BibleDef`

文件：`bibles.json`

```csharp
public sealed record BibleDef
```

图鉴条目（`bibles.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `kind` | `string` | "" | 条目类型（原样字符串；`crop` 表示作物条目，作物发现时自动登记）。 |
| `target` | `string` | "" | 关联的内容 id（作物条目的 `Kind` = `crop` 时是作物 id）。 |
| `rank` | `int` | 0 | 排序权重。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `InvestmentDef`

文件：`investments.json`

```csharp
public sealed record InvestmentDef
```

投资（`investments.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `cost` | `long` | 0 | 首次入股金额。 |
| `cost_up_percent` | `int` | 0 | 每次再入股涨价的百分比。 |
| `monthly_dividend` | `long` | 0 | 每月基础分红。 |
| `volatility_bp` | `int` | 0 | 分红波动幅度（万分比）：每月在 ±本值 范围内按确定性哈希偏移。 |
| `sell_bonus_bp` | `int` | 0 | 入股后提供的全局售价加成（万分比）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `PlaceEffect`

场所效果。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Satisfaction` | 0 | `satisfaction` | 游客满意度加成（点值）。 |
| `SaleBonusBp` | 1 | `sale_bonus_bp` | 全局售价加成（万分比）。 |
| `TourAppeal` | 2 | `tour_appeal` | 观光吸引力加成（点值）。 |

#### `PlaceDef`

文件：`places.json`

```csharp
public sealed record PlaceDef
```

场所（`places.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `cost` | `long` | 0 | 开放费。 |
| `requires_buildings` | `int` | 0 | 开放条件：已建成建筑总数至少这么多。 |
| `requires_building` | `string` | "" | 开放条件：必须建成的建筑 id；空表示不要求。 |
| `requires_research` | `string` | "" | 开放条件：必须完成的研究 id；空表示不要求。 |
| `effect` | `PlaceEffect` | "satisfaction" | 开放后的效果类型。 |
| `effect_value` | `int` | 0 | 效果数值（含义随 [`PlaceDef.Effect`](content.md#placedef)）。 |
| `term_explain` | `string` | "" | 开放条件的说明文本（表现层用）。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `TourDef`

文件：`tours.json`

```csharp
public sealed record TourDef
```

观光点（`tours.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `character_id` | `string` | "" | 主持的角色 id；空表示不关联角色。 |
| `num` | `int` | 1 | 到访人数。 |
| `score_base` | `int` | 100 | 评分基数（默认 100）。 |
| `appeal` | `int` | 0 | 观光点自身的吸引力。 |
| `popular` | `int` | 0 | 观光点自身的人气。 |
| `exec_cost` | `long` | 0 | 执行费。 |
| `cooldown_months` | `int` | 1 | 两次执行之间的冷却月数（默认 1）。 |
| `min_buildings` | `int` | 0 | 发现条件：已建成建筑总数至少这么多。 |
| `discover_building` | `string` | "" | 发现条件：必须建成的建筑 id；空表示不要求。 |
| `discover_crop` | `string` | "" | 发现条件：仓库里必须有的作物 id；空表示不要求。 |
| `money_min` | `long` | 0 | 金币奖励下限。 |
| `money_max` | `long` | 0 | 金币奖励上限。 |
| `research_min` | `int` | 0 | 研究点奖励下限（1 点折 1 金）。 |
| `research_max` | `int` | 0 | 研究点奖励上限（1 点折 1 金）。 |
| `ratio_item` | `int` | 0 | 掉落掷点小于本值（百分比）时掉落道具。 |
| `ratio_research_point` | `int` | 0 | 掉落掷点小于本值（百分比）时获得研究点。 |
| `ratio_money` | `int` | 0 | 原样透传：金币掉落比例（原实现未接线）。 |
| `drop_items` | `IReadOnlyList<TourDropDef>` | [] | 道具掉落表：掷点落在哪一行的累计阈值内就掉哪一件，数量恒 1。 |
| `score_ratio` | `IReadOnlyList<int[]>` | [] | 评分权重表：行 = 性别（0、1），列 = 世代（0..3），值 = 该角色到访时建筑人气计入评分的百分比。 空表表示按 100% 计。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `TourDropDef`

```csharp
public sealed record TourDropDef(int ThresholdPercent, string ItemId);
```

观光掉落表的一行。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `threshold_percent` | `int` | 必填 | 累计概率阈值（百分比）。 |
| `item_id` | `string` | 必填 | 掉落的道具 id。 |

#### `CharacterDef`

文件：`characters.json`

```csharp
public sealed record CharacterDef
```

角色（`characters.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `discovered_at_start` | `bool` | false | 新档开局是否已发现。 |
| `init_stamina` | `int` | 100 | 初始体力（默认 100）。 |
| `init_power` | `int` | 0 | 初始力量。 |
| `init_brain` | `int` | 0 | 初始脑力。 |
| `come_interval_ticks` | `int` | 0 | 到访间隔（tick）。 |
| `crop` | `string` | "" | 偏好的作物 id；附近有同作物建筑时满足度增益翻倍。 |
| `gender` | `int` | 0 | 性别（0 或 1；观光评分权重表的行下标）。 |
| `generation` | `int` | 0 | 世代（0..3；观光评分权重表的列下标）。 |
| `max_stamina` | `int` | 100 | 原样透传：体力上限。 |
| `max_power` | `int` | 100 | 原样透传：力量上限。 |
| `max_brain` | `int` | 100 | 原样透传：脑力上限。 |
| `satisfaction_max` | `int` | 100 | 原样透传：满足度上限（模拟层使用调参常量）。 |
| `init_salary` | `long` | 0 | 原样透传：初始薪资。 |
| `enter_cost` | `long` | 0 | 原样透传：登场费。 |
| `animal_type` | `int` | 0 | 原样透传：形象编号。 |
| `face` | `int` | 0 | 原样透传：形象编号。 |
| `body` | `int` | 0 | 原样透传：形象编号。 |
| `talk` | `int` | 0 | 原样透传：形象编号。 |
| `height` | `int` | 0 | 原样透传：形象编号。 |
| `physique` | `int` | 0 | 原样透传：形象编号。 |
| `type` | `int` | 0 | 原样透传：类型编号。 |
| `group` | `IReadOnlyList<int>` | [] | 原样透传：分组。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### 顾客、对手、评鉴、排行与害虫

#### `TasteKind`

顾客口味偏好：对应作物八维元素里的某一维。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Sweet` | 0 | `sweet` | 甜（元素第 0 维）。 |
| `Sour` | 1 | `sour` | 酸（元素第 1 维）。 |
| `Bitter` | 2 | `bitter` | 苦（元素第 2 维）。 |
| `Umami` | 3 | `umami` | 鲜（元素第 4 维）。 |

#### `CustomerDef`

文件：`customers.json`

```csharp
public sealed record CustomerDef
```

顾客（`customers.json`）：每天轮换一位顾客下订单。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `crop` | `string` | "" | 采购的作物 id。 |
| `units` | `int` | 0 | 订单需求量。 |
| `bonus_bp` | `int` | 0 | 顾客加价（万分比，按货物金额计）。 |
| `taste` | `TasteKind` | "sweet" | 口味偏好：作物对应元素越高，口味溢价越多。 |
| `taste_premium_bp` | `int` | 0 | 口味溢价上限（万分比，按口味强度折算）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `RivalDef`

文件：`rivals.json`

```csharp
public sealed record RivalDef
```

排名对手（`rivals.json`）：农场价值分榜单里的电脑对手。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `score` | `long` | 0 | 对手的农场价值分。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `ContestType`

评鉴计分维度。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `TasteSum` | 0 | `taste_sum` | 四维口味之和。 |
| `Taste0` | 1 | `taste_0` | 鲜味。 |
| `Taste1` | 2 | `taste_1` | 食感。 |
| `Taste2` | 3 | `taste_2` | 香气。 |
| `Taste3` | 4 | `taste_3` | 外观。 |
| `TasteSumAlt` | 5 | `taste_sum_alt` | 四维口味之和（与 [`ContestType.TasteSum`](content.md#contesttype) 同口径）。 |
| `Element0` | 6 | `element_0` | 元素第 0 维（甜）。 |
| `Element1` | 7 | `element_1` | 元素第 1 维（酸）。 |
| `Element2` | 8 | `element_2` | 元素第 2 维（苦）。 |
| `Element3` | 9 | `element_3` | 元素第 3 维（咸）。 |
| `Element4` | 10 | `element_4` | 元素第 4 维（鲜）。 |
| `Element5` | 11 | `element_5` | 元素第 5 维（爽）。 |
| `Element6` | 12 | `element_6` | 元素第 6 维（香）。 |
| `Element7` | 13 | `element_7` | 元素第 7 维（口感）。 |

#### `ContestDef`

文件：`contests.json`

```csharp
public sealed record ContestDef
```

评鉴（`contests.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `crop` | `string` | "" | 参赛作物 id。 |
| `required_units` | `int` | 0 | 提交的作品数量。 |
| `entry_fee` | `long` | 0 | 报名费。 |
| `score_per_unit` | `int` | 0 | 每单位作品的基础得分。 |
| `quality_bonus_bp` | `int` | 0 | 品质每升一级的得分加成（万分比）。 |
| `min_score` | `int` | 0 | 获奖线：得分低于它没有奖金。 |
| `prize_gold` | `long` | 0 | 第一名奖金。 |
| `second_prize_bp` | `int` | 6000 | 第二名奖金占第一名的比例（万分比，默认 6000）。 |
| `third_prize_bp` | `int` | 3000 | 第三名奖金占第一名的比例（万分比，默认 3000）。 |
| `price_bonus_percent` | `int` | 0 | 夺冠后该作物的售价加成（百分比，永久生效）。 |
| `popular_bonus_percent` | `int` | 0 | 夺冠后该作物的人气加成（百分比，永久生效）。 |
| `type` | `ContestType` | "taste_sum" | 计分维度。 |
| `judgement` | `IReadOnlyList<int>` | [] | 评委维度序列（原样透传；非空表示这张评鉴带评分表）。 |
| `rival_taste` | `IReadOnlyList<int[]>` | [] | 对手口味表：每行一位对手（口味型取前 4 项，元素型取前 8 项）。 与 [`ContestDef.Judgement`](content.md#contestdef) 同时非空时按表计分，行数即对手数。 |
| `rival_count` | `int` | 0 | 没有评分表时的电脑参赛者数。 |
| `rival_base_score` | `int` | 0 | 没有评分表时对手的底分。 |
| `rival_spread` | `int` | 0 | 没有评分表时对手分数的浮动范围。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `RankingFarmType`

农场榜的排名依据。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Sales` | 0 | `sales` | 销售额。 |
| `Quantity` | 1 | `quantity` | 产量。 |
| `Popular` | 2 | `popular` | 人气。 |
| `Resident` | 3 | `resident` | 居民数。 |

#### `RankingBonusType`

农场榜里程碑奖励的发放形式。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Gold` | 0 | `gold` | 金币。 |
| `ResearchPoint` | 1 | `research_point` | 研究点（按 1 点 = 1 金发放）。 |

#### `RankingFarmDef`

文件：`ranking_farms.json`

```csharp
public sealed record RankingFarmDef
```

农场榜（`ranking_farms.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `type` | `RankingFarmType` | "sales" | 排名依据。 |
| `top10` | `IReadOnlyList<long>` | [] | 前 10 名的门槛值（降序）。 |
| `bonus_type` | `RankingBonusType` | "gold" | 里程碑奖励的发放形式。 |
| `bonus_value` | `int` | 0 | 奖励数值。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `RankingCropDef`

文件：`ranking_crops.json`

```csharp
public sealed record RankingCropDef
```

作物产量榜（`ranking_crops.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `crop` | `string` | "" | 上榜作物 id。 |
| `top10` | `IReadOnlyList<int>` | [] | 前 10 名的年产量门槛（降序）。 |
| `bonus_rank1` | `long` | 0 | 第一名的年度奖励。 |
| `bonus_rank10` | `long` | 0 | 进入前 10 名的年度奖励。 |
| `bonus_rank30` | `long` | 0 | 进入前 30 名的年度奖励。 |
| `flag` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `PestDef`

文件：`pests.json`

```csharp
public sealed record PestDef
```

害虫（`pests.json`）。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `description` | `string` | "" | 说明文本。 |
| `chance_bp` | `int` | 0 | 每株作物每天的发生概率（万分比）。 |
| `growth_bp` | `int` | 10000 | 虫害期间的生长倍率（万分比，默认 10000）。 |
| `quality_penalty` | `int` | 0 | 收获时扣减的品质级数（0..4）。 |
| `duration_ticks` | `int` | 0 | 持续 tick 数；到期自动清除。 |
| `spawn_hour` | `int` | 6 | 每天判定的时刻（小时，默认 6）。 |
| `crops` | `IReadOnlyList<string>` | [] | 限定的作物 id；空表示不限。 |
| `seasons` | `IReadOnlyList<int>` | [] | 限定的季节；空表示不限。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### 月度事件、剧情、延迟事件与日志

#### `EventDef`

文件：`events.json`

```csharp
public sealed record EventDef
```

月度事件（`events.json`）：每月触发一次。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `text` | `string` | "" | 事件正文（表现层用）。 |
| `gold_delta` | `long` | 0 | 金币变化（正数为收入）。 |
| `gift_crop` | `string` | "" | 赠礼作物 id；空表示没有赠礼。 |
| `gift_units` | `int` | 0 | 赠礼单位数。 |
| `water_all` | `bool` | false | 是否给全田作物补满水分。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `StoryDef`

文件：`stories.json`

```csharp
public sealed record StoryDef
```

剧情（`stories.json`）：到月份后上架，玩家逐节点选择。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `title` | `string` | "" | 标题。 |
| `month` | `int` | 0 | 出现的月序号。 |
| `body` | `string` | "" | 根层正文。 |
| `choices` | `IReadOnlyList<StoryChoiceDef>` | [] | 根层选项。 |
| `nodes` | `IReadOnlyList<StoryNodeDef>` | [] | 分支节点（按声明顺序编号；状态里的节点下标 0 表示根层，n ≥ 1 表示第 n-1 项）。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `StoryNodeDef`

```csharp
public sealed record StoryNodeDef(string Id, string Body, IReadOnlyList<StoryChoiceDef> Choices);
```

剧情的一个分支节点。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | 节点 id（选项的 `next` 指向它）。 |
| `body` | `string` | 必填 | 节点正文。 |
| `choices` | `IReadOnlyList<StoryChoiceDef>` | 必填 | 节点选项。 |

#### `StoryChoiceDef`

```csharp
public sealed record StoryChoiceDef
```

剧情的一个选项。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `label` | `string` | "" | 选项文本。 |
| `next` | `string` | "" | 跳转的节点 id；空表示剧情到此结束。 |
| `gold_delta` | `long` | 0 | 金币变化（正数为收入；余额不足时截断）。 |
| `gift_crop` | `string` | "" | 赠礼作物 id；空表示没有赠礼。 |
| `gift_units` | `int` | 0 | 赠礼单位数。 |
| `water_all` | `bool` | false | 是否给全田作物补满水分。 |

#### `DelayedEffect`

延迟事件的效果类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Gold` | 0 | `gold` | 金币变化。 |
| `Crop` | 1 | `crop` | 赠送作物（品质 0，并登记图鉴）。 |
| `Water` | 2 | `water` | 给全田作物补满水分并清除干旱与涝害计数。 |

#### `DelayedEventDef`

文件：`delayed_events.json`

```csharp
public sealed record DelayedEventDef
```

延迟事件（`delayed_events.json`）：排期后到点触发。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `wait_ticks` | `int` | 0 | 排期后延迟多少 tick 触发。 |
| `effect` | `DelayedEffect` | "gold" | 效果类型。 |
| `effect_value` | `int` | 0 | 效果数值（金币变化量或赠礼数量）。 |
| `crop` | `string` | "" | 赠礼作物 id（[`DelayedEffect.Crop`](content.md#delayedeffect) 必填）。 |
| `hour` | `int` | -1 | 只在当天这个小时触发；-1 表示不限。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `EventLogDef`

文件：`event_log.json`

```csharp
public sealed record EventLogDef
```

事件日志模板（`event_log.json`）。模拟层在对应事件发生时自动追加一条记录；
[`EventLogDef.Trigger`](content.md#eventlogdef) 为 [`LogTrigger.None`](content.md#logtrigger) 的模板只能通过命令追加。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `text` | `string` | "" | 日志正文；`{0}` 会被替换成 [`EventLogEntry.Value`](state.md#eventlogentry)。 |
| `trigger` | `LogTrigger` | "none" | 触发器。 |
| `icon` | `int` | 0 | 图标编号（表现层用）。 |
| `kind` | `string` | "" | 分类标记（表现层用）。 |
| `type` | `int` | 0 | 原样透传：类型编号。 |
| `clear_point` | `int` | 0 | 原样透传：清理点数。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `LogTrigger`

事件日志触发器：哪种事件发生时追加这条模板。数值列是写入日志的
[`EventLogEntry.Value`](state.md#eventlogentry) 的含义。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `None` | 0 | `none` | 不自动触发。 |
| `CropPlanted` | 1 | `crop_planted` | 作物种下；数值 = 1。 |
| `CropMatured` | 2 | `crop_matured` | 作物成熟；数值 = 1。 |
| `CropDied` | 3 | `crop_died` | 作物死亡；数值 = 死亡原因。 |
| `CropHarvested` | 4 | `crop_harvested` | 作物收获；数值 = 收获单位数。 |
| `PestAppeared` | 5 | `pest_appeared` | 出现虫害；数值 = 1。 |
| `PestCleared` | 6 | `pest_cleared` | 虫害结束；数值 = 1。 |
| `WeatherChanged` | 7 | `weather_changed` | 天气改变；数值 = 天气句柄。 |
| `DisasterStarted` | 8 | `disaster_started` | 发生灾害；数值 = 被清除的作物数。 |
| `WorkerHired` | 9 | `worker_hired` | 雇了工人；数值 = 1。 |
| `WorkerFired` | 10 | `worker_fired` | 解雇工人；数值 = 1。 |
| `WorkerAteLunch` | 11 | `worker_ate_lunch` | 工人吃午饭；数值 = 体力恢复量。 |
| `WorkerEquipmentBought` | 12 | `worker_equipment_bought` | 工人买装备；数值 = 1。 |
| `BuildingPlaced` | 13 | `building_placed` | 放置建筑；数值 = 建造费。 |
| `BuildingCompleted` | 14 | `building_completed` | 建筑完工；数值 = 1。 |
| `BuildingDemolished` | 15 | `building_demolished` | 拆除建筑；数值 = 金币变化。 |
| `RoadPlaced` | 16 | `road_placed` | 铺路；数值 = 铺路费。 |
| `RoadRemoved` | 17 | `road_removed` | 拆路；数值 = 金币变化。 |
| `LandPurchased` | 18 | `land_purchased` | 买地；数值 = 地价。 |
| `ObstacleCleared` | 19 | `obstacle_cleared` | 清理山石；数值 = 清理费。 |
| `PlotTilled` | 20 | `plot_tilled` | 复耕；数值 = 开垦费。 |
| `PlotFallowed` | 21 | `plot_fallowed` | 撂荒；数值 = 1。 |
| `FactoryJobStarted` | 22 | `factory_job_started` | 加工开工；数值 = 成品单位数。 |
| `FactoryJobCompleted` | 23 | `factory_job_completed` | 加工完成；数值 = 成品单位数。 |
| `Combined` | 24 | `combined` | 组合完成；数值 = 成品单位数。 |
| `ItemBought` | 25 | `item_bought` | 买道具；数值 = 买后的持有数。 |
| `ItemUsed` | 26 | `item_used` | 用道具；数值 = 受影响的地块数。 |
| `AnimalBought` | 27 | `animal_bought` | 买动物；数值 = 1。 |
| `AnimalsFed` | 28 | `animals_fed` | 喂动物；数值 = 喂到的头数。 |
| `AnimalProduced` | 29 | `animal_produced` | 动物产出；数值 = 产出单位数。 |
| `Gathered` | 30 | `gathered` | 采集；数值 = 采到的单位数。 |
| `VehicleBought` | 31 | `vehicle_bought` | 买车；数值 = 购车费。 |
| `VehicleUpgraded` | 32 | `vehicle_upgraded` | 升级车辆；数值 = 升级后的等级。 |
| `CropSold` | 33 | `crop_sold` | 卖货；数值 = 收入。 |
| `LicensePurchased` | 34 | `license_purchased` | 解锁执照；数值 = 费用。 |
| `ResearchPurchased` | 35 | `research_purchased` | 完成研究；数值 = 费用。 |
| `PlaceOpened` | 36 | `place_opened` | 开放场所；数值 = 费用。 |
| `InvestmentPurchased` | 37 | `investment_purchased` | 入股；数值 = 本次入股金额。 |
| `InvestmentDividendPaid` | 38 | `investment_dividend_paid` | 收到分红；数值 = 分红金额。 |
| `BibleDiscovered` | 39 | `bible_discovered` | 图鉴发现；数值 = 累计次数。 |
| `SkillGranted` | 40 | `skill_granted` | 获得技能；数值 = 1。 |
| `CharacterDiscovered` | 41 | `character_discovered` | 发现角色；数值 = 1。 |
| `CharacterVisited` | 42 | `character_visited` | 角色到访；数值 = 满足度增量。 |
| `TourDiscovered` | 43 | `tour_discovered` | 发现观光点；数值 = 1。 |
| `TourExecuted` | 44 | `tour_executed` | 执行观光；数值 = 评分。 |
| `DeliveryOrderCreated` | 45 | `delivery_order_created` | 生成订单；数值 = 需求数量。 |
| `DeliveryOrderFulfilled` | 46 | `delivery_order_fulfilled` | 订单交货；数值 = 收入。 |
| `DeliveryOrderExpired` | 47 | `delivery_order_expired` | 订单过期；数值 = 1。 |
| `RequestAppeared` | 48 | `request_appeared` | 委托上架；数值 = 1。 |
| `RequestAccepted` | 49 | `request_accepted` | 接下委托；数值 = 1。 |
| `RequestDelivered` | 50 | `request_delivered` | 交付委托；数值 = 交付数量。 |
| `RequestCompleted` | 51 | `request_completed` | 委托完成；数值 = 奖励金币。 |
| `RequestExpired` | 52 | `request_expired` | 委托过期；数值 = 1。 |
| `ContestOpened` | 53 | `contest_opened` | 评鉴开放；数值 = 1。 |
| `ContestEntered` | 54 | `contest_entered` | 评鉴报名；数值 = 报名费。 |
| `ContestJudged` | 55 | `contest_judged` | 评鉴评分；数值 = 名次。 |
| `StoryAvailable` | 56 | `story_available` | 剧情上架；数值 = 1。 |
| `StoryChoiceMade` | 57 | `story_choice_made` | 剧情选择；数值 = 金币变化。 |
| `StoryResolved` | 58 | `story_resolved` | 剧情结束；数值 = 1。 |
| `MonthlyEventTriggered` | 59 | `monthly_event_triggered` | 月度事件；数值 = 金币变化。 |
| `DelayedEventFired` | 60 | `delayed_event_fired` | 延迟事件；数值 = 金币变化。 |
| `MonthlyFinanceSettled` | 61 | `monthly_finance_settled` | 月末财务；数值 = 工资总额。 |
| `TourismIncomePaid` | 62 | `tourism_income_paid` | 门票结算；数值 = 门票收入。 |
| `RankingCropSettled` | 63 | `ranking_crop_settled` | 作物产量榜结算；数值 = 名次。 |
| `RankingFarmImproved` | 64 | `ranking_farm_improved` | 农场榜刷新；数值 = 名次。 |
| `FarmScoreSettled` | 65 | `farm_score_settled` | 农场价值分结算；数值 = 价值分。 |
| `VisitorArrived` | 66 | `visitor_arrived` | 游客入园；数值 = 1。 |
| `VisitorPurchased` | 67 | `visitor_purchased` | 游客购物；数值 = 零售收入。 |
| `VisitorDeparted` | 68 | `visitor_departed` | 游客离园；数值 = 消费金额。 |

### 建筑模型与内置物件

#### `ChipModelDef`

文件：`chip_models.json`

```csharp
public sealed record ChipModelDef
```

建筑模型（`chip_models.json`）：占地结构与外观数据，全部供表现层使用，模拟层不解释。

模拟层只读 [`ChipItemDef`](content.md#chipitemdef) 的人气与吸引力加成；这张表的字段都是原样透传。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `explain` | `string` | "" | 说明文本。 |
| `crop` | `string` | "" | 关联作物 id。 |
| `width` | `int` | 0 | 占地宽（格）。 |
| `height` | `int` | 0 | 占地高（格）。 |
| `size_width` | `int` | 0 | 模型宽（像素单位）。 |
| `size_height` | `int` | 0 | 模型高（像素单位）。 |
| `visual_height` | `int` | 0 | 表现高度。 |
| `depth` | `int` | 0 | 模型深度。 |
| `dir` | `int` | 0 | 朝向。 |
| `rotate_flag` | `int` | 0 | 是否可旋转。 |
| `structure` | `IReadOnlyList<int[]>` | [] | 占地结构（每行一格）。 |
| `structure_frame` | `IReadOnlyList<int[]>` | [] | 占地结构的帧数据。 |
| `placements` | `IReadOnlyList<int[]>` | [] | 摆放数据。 |
| `frame` | `int` | 0 | 外观帧。 |
| `fukidashi` | `IReadOnlyList<int>` | [] | 气泡数据。 |
| `chip_items` | `IReadOnlyList<int>` | [] | 内置物件下标。 |
| `type` | `int` | 0 | 类型编号。 |
| `category` | `int` | 0 | 分类编号。 |
| `buildable` | `bool` | false | 是否可建造。 |
| `build_wait` | `int` | 0 | 建造等待。 |
| `walkable` | `bool` | false | 是否可通行。 |
| `walk_ratio` | `int` | 0 | 通行比例。 |
| `cost` | `int` | 0 | 造价。 |
| `price` | `int` | 0 | 售价。 |
| `upkeep` | `int` | 0 | 维护费。 |
| `company` | `int` | 0 | 所属公司编号。 |
| `init_popular` | `int` | 0 | 初始人气。 |
| `init_appeal` | `int` | 0 | 初始吸引力。 |
| `init_ground_power` | `int` | 0 | 初始地力。 |
| `init_earnings` | `int` | 0 | 初始收益。 |
| `satisfaction` | `int` | 0 | 满意度。 |
| `bonus_power` | `int` | 0 | 力量加成。 |
| `bonus_brain` | `int` | 0 | 脑力加成。 |
| `bonus_stamina` | `int` | 0 | 体力加成。 |
| `have_num` | `int` | 0 | 持有数量。 |
| `use_time` | `int` | 0 | 使用时间。 |
| `queue_type` | `int` | 0 | 队列类型。 |
| `research` | `int` | 0 | 研究编号。 |
| `research_range` | `int` | 0 | 研究范围。 |
| `cmb_flag` | `int` | 0 | 组合标志。 |
| `parent_map_chip` | `int` | 0 | 父模型编号。 |
| `joint_map_chip` | `int` | 0 | 拼接模型编号。 |
| `flags` | `int` | 0 | 标志位。 |
| `seb` | `int` | 0 | 原样透传：SEB 数值。 |
| `seb_use` | `int` | 0 | 原样透传：SEB 使用标记。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

#### `ChipItemDef`

文件：`chip_items.json`

```csharp
public sealed record ChipItemDef
```

建筑内置物件（`chip_items.json`）：建筑通过 [`BuildingDef.ChipItems`](content.md#buildingdef) 引用，
提供人气与吸引力加成。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | "" | 稳定 id。 |
| `name` | `string` | "" | 显示名。 |
| `bonus_popular` | `int` | 0 | 人气加成。 |
| `bonus_appeal` | `int` | 0 | 吸引力加成。 |
| `bonus_price` | `int` | 0 | 原样透传：售价加成。 |
| `elements` | `IReadOnlyList<int>` | [] | 原样透传：八维元素。 |
| `num` | `int` | 0 | 原样透传：数量。 |
| `icon` | `int` | 0 | 图标编号（表现层用）。 |
| `flags` | `int` | 0 | 原样透传：标志位。 |
| `source` | `string` | "" | 数据来源标记（原样透传）。 |

### mod 清单与声明式扩展

mod 清单与声明式扩展的 JSON 形状以 `docs/06-数据格式.md` 的「mod」一节为准（例如 `features[].id` 对应 `ModFeatureInfo.FeatureId`，`blueprints[].components` 是嵌套对象）。下表的「JSON 键」是属性名的 snake_case；标「不在 JSON 里」的成员由加载器填入。

#### `ModInfo`

文件：`mod.json（各 mod 合并）`

```csharp
public sealed record ModInfo(string Id, string PackageDirectory, string Name, string Version, int ApiVersion, IReadOnlyList<string> Depends, IReadOnlyList<string> LoadAfter, IReadOnlyList<ModFeatureInfo> Features);
```

一个已加载的 mod。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | mod 稳定 id。 |
| —（不在 JSON 里） | `string` | 必填 | mod 包目录的路径（`modsRoot` 与包目录名拼成；`modsRoot` 是相对路径时结果也是相对路径）。不在 `mod.json` 里，由加载器拼出；上层用它定位 [`ModFeatureInfo.ScriptPath`](content.md#modfeatureinfo)。 |
| `name` | `string` | 必填 | 显示名。 |
| `version` | `string` | 必填 | 版本号文本。 |
| `api_version` | `int` | 必填 | mod 声明的接口版本。 |
| `depends` | `IReadOnlyList<string>` | 必填 | 硬依赖（`id` / `id>=x.y.z` / `id=x.y.z`）。 |
| `load_after` | `IReadOnlyList<string>` | 必填 | 软排序（只影响加载顺序）。 |
| `features` | `IReadOnlyList<ModFeatureInfo>` | 必填 | 脚本功能入口（由上层加载，模拟层不执行脚本）。 |

#### `ModFeatureInfo`

```csharp
public sealed record ModFeatureInfo(string ModId, string FeatureId, string Type, string Title, int Order, string ScriptPath, string ConfigJson);
```

mod 的一个脚本功能入口。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| —（不在 JSON 里） | `string` | 必填 | 所属 mod id；不在 `mod.json` 里，由加载器填入。 |
| `feature_id` | `string` | 必填 | 包内唯一的功能 id。 |
| `type` | `string` | 必填 | 功能类型（原样透传，模拟层不解释；上层按它决定怎么加载脚本）。 |
| `title` | `string` | 必填 | 显示标题。 |
| `order` | `int` | 必填 | 排序权重，越小越靠前。 |
| `script_path` | `string` | 必填 | 包内脚本相对路径。 |
| `config_json` | `string` | 必填 | 功能配置（原样 JSON 文本，模拟层不解析）。 |

#### `ModFieldType`

mod 动态组件的字段类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `Int` | 0 | `int` | 32 位整数。 |
| `Long` | 1 | `long` | 64 位整数。 |
| `Bool` | 2 | `bool` | 布尔值（内存与存档里存 0/1）。 |

#### `ModFieldSchema`

```csharp
public sealed record ModFieldSchema(string Name, ModFieldType Type, long Default, long? Min, long? Max);
```

mod 动态组件的一个字段。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `name` | `string` | 必填 | 字段名（小写字母、数字、下划线；`_v` 保留）。 |
| `type` | `ModFieldType` | 必填 | 字段类型。 |
| `default` | `long` | 必填 | 默认值。 |
| `min` | `long?` | 必填 | 下界（含）；null 表示不限。 |
| `max` | `long?` | 必填 | 上界（含）；null 表示不限。 |

#### `ModMigrationOpKind`

mod 动态组件的迁移操作类型。

JSON 表示：字符串（见「JSON 名」列）。

| 成员 | 值 | JSON 名 | 说明 |
|---|---|---|---|
| `AddField` | 0 | `add_field` | 新增字段。 |
| `RenameField` | 1 | `rename_field` | 重命名字段。 |
| `DropField` | 2 | `drop_field` | 删除字段。 |

#### `ModMigrationOp`

```csharp
public sealed record ModMigrationOp(ModMigrationOpKind Kind, string Name, string? From, string? To, ModFieldType Type, long Default);
```

一步迁移操作。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `kind` | `ModMigrationOpKind` | 必填 | 操作类型。 |
| `name` | `string` | 必填 | 目标字段名（新增/删除时使用）。 |
| `from` | `string?` | 必填 | 原字段名（重命名时使用）。 |
| `to` | `string?` | 必填 | 新字段名（重命名时使用）。 |
| `type` | `ModFieldType` | 必填 | 新增字段的类型。 |
| `default` | `long` | 必填 | 新增字段的默认值。 |

#### `ModMigration`

```csharp
public sealed record ModMigration(int From, int To, IReadOnlyList<ModMigrationOp> Ops);
```

一次版本迁移：从 `From` 升到 `To`。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `from` | `int` | 必填 | 源版本。 |
| `to` | `int` | 必填 | 目标版本。 |
| `ops` | `IReadOnlyList<ModMigrationOp>` | 必填 | 按顺序执行的操作。 |

#### `ModComponentSchema`

文件：`mod.json（各 mod 合并）`

```csharp
public sealed record ModComponentSchema(string Id, int SchemaVersion, IReadOnlyList<ModFieldSchema> Fields, IReadOnlyList<ModMigration> Migrations);
```

mod 动态组件的冻结 schema。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | 组件 id（`<modId>:<name>`）。 |
| `schema_version` | `int` | 必填 | 当前 schema 版本。 |
| `fields` | `IReadOnlyList<ModFieldSchema>` | 必填 | 字段（顺序即内存行与存档字段顺序）。 |
| `migrations` | `IReadOnlyList<ModMigration>` | 必填 | 版本迁移链。 |

#### `ModFieldValue`

```csharp
public readonly record struct ModFieldValue(string Field, long Value);
```

蓝图里的一个字段初值。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `field` | `string` | 必填 | 字段名。 |
| `value` | `long` | 必填 | 初值。 |

#### `ModBlueprintPart`

```csharp
public sealed record ModBlueprintPart(string ComponentId, IReadOnlyList<ModFieldValue> Values);
```

蓝图的一部分：一个组件及其初值。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `component_id` | `string` | 必填 | 组件 id。 |
| `values` | `IReadOnlyList<ModFieldValue>` | 必填 | 字段初值（未列出的字段取 schema 默认值）。 |

#### `ModBlueprintDef`

文件：`mod.json（各 mod 合并）`

```csharp
public sealed record ModBlueprintDef(string Id, bool Singleton, IReadOnlyList<ModBlueprintPart> Parts);
```

mod 蓝图：一组动态组件的组合，生成时整体落地。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | 蓝图 id（`<modId>:<name>`）。 |
| `singleton` | `bool` | 必填 | 是否单例（新档与读档后世界里没有它就补一个实体）。 |
| `parts` | `IReadOnlyList<ModBlueprintPart>` | 必填 | 组件清单（按声明顺序）。 |

#### `ModSystemInfo`

文件：`mod.json（各 mod 合并）`

```csharp
public sealed record ModSystemInfo(string Id, string ModId, string Hook, int Priority, string ProgramJson);
```

mod 声明式系统。

| JSON 键 | 类型 | 默认值 | 说明 |
|---|---|---|---|
| `id` | `string` | 必填 | 系统 id（`<modId>:<name>`）。 |
| `mod_id` | `string` | 必填 | 所属 mod id。 |
| `hook` | `string` | 必填 | 挂点：`before:<systemId>` 或 `after:<systemId>`。 |
| `priority` | `int` | 必填 | 同挂点内的优先级，越小越先。 |
| `program_json` | `string` | 必填 | 白名单指令程序（JSON 数组文本）。 |

#### `ModLimits`

```csharp
public static class ModLimits
```

mod 运行期限制。

| 常量 | 值 | 说明 |
|---|---|---|
| `MaxVisitsPerSystem` | `4096` | 单个 mod 系统单 tick 的实体访问预算。 |
| `MaxVisitsPerTick` | `20000` | 全部 mod 系统单 tick 的实体访问总预算。 |
| `MaxProgramDepth` | `64` | 指令程序的最大嵌套深度。 |

### 内容文件名

#### `ContentFiles`

```csharp
public static class ContentFiles
```

数据根目录下的文件名。每张内容表一个 JSON 文件，顶层是数组；单例文件顶层是对象。

| 常量 | 值 | 说明 |
|---|---|---|
| `Time` | `"time.json"` | 时间与日历参数。 |
| `Calendar` | `"calendar.json"` | 季节与小时天气表。 |
| `Constants` | `"constants.json"` | 全局常量。 |
| `Tuning` | `"tuning.json"` | 调参常量。 |
| `Map` | `"map.json"` | 地图布局。 |
| `NewGame` | `"new_game.json"` | 新档配置。 |
| `Tourism` | `"tourism.json"` | 观光参数。 |
| `Crops` | `"crops.json"` | 作物。 |
| `Skills` | `"skills.json"` | 技能。 |
| `SkillShop` | `"skill_shop.json"` | 技能商店配置。 |
| `Weathers` | `"weathers.json"` | 天气。 |
| `WeatherWeeks` | `"weather_weeks.json"` | 天气硬表。 |
| `Buildings` | `"buildings.json"` | 建筑。 |
| `Combinations` | `"combinations.json"` | 建筑组合。 |
| `CombinationRecipes` | `"combination_recipes.json"` | 组合配方。 |
| `FactoryRecipes` | `"factory_recipes.json"` | 加工配方。 |
| `Workers` | `"workers.json"` | 工人模板。 |
| `Equipment` | `"equipment.json"` | 工人装备。 |
| `Items` | `"items.json"` | 道具。 |
| `Lunches` | `"lunch.json"` | 午饭菜单。 |
| `Animals` | `"animals.json"` | 动物。 |
| `Gathering` | `"gathering.json"` | 采集点。 |
| `Land` | `"land.json"` | 待售土地。 |
| `Vehicles` | `"vehicles.json"` | 车辆。 |
| `Licenses` | `"licenses.json"` | 执照。 |
| `Research` | `"research.json"` | 研究。 |
| `Requests` | `"requests.json"` | 委托。 |
| `Customers` | `"customers.json"` | 顾客。 |
| `Rivals` | `"rivals.json"` | 排名对手。 |
| `Contests` | `"contests.json"` | 评鉴。 |
| `RankingFarms` | `"ranking_farms.json"` | 农场榜。 |
| `RankingCrops` | `"ranking_crops.json"` | 作物产量榜。 |
| `Pests` | `"pests.json"` | 害虫。 |
| `Events` | `"events.json"` | 月度事件。 |
| `Stories` | `"stories.json"` | 剧情。 |
| `DelayedEvents` | `"delayed_events.json"` | 延迟事件。 |
| `EventLog` | `"event_log.json"` | 事件日志模板。 |
| `Bibles` | `"bibles.json"` | 图鉴条目。 |
| `Investments` | `"investments.json"` | 投资。 |
| `Places` | `"places.json"` | 场所。 |
| `Tours` | `"tours.json"` | 观光点。 |
| `Characters` | `"characters.json"` | 角色。 |
| `ChipModels` | `"chip_models.json"` | 建筑模型。 |
| `ChipItems` | `"chip_items.json"` | 建筑内置物件。 |
| `ModManifest` | `"mod.json"` | mod 清单文件名（位于每个 mod 目录下）。 |
