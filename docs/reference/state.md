# 状态组件参考

> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。
> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。
> 契约版本：1.0.0。
> 组件是无状态的纯数据结构（`struct`），只描述实体的一个方面；实体是组件的组合。
> 「键」列：带键组件给出 `Key` 的取值（世界据此维护「键 → 实体」索引）；「单例」表示全场景只有一个实体。

## 索引

| 组件 | 键 | 说明 |
|---|---|---|
| [`Animal`](#animal) | — | 一头动物。 |
| [`BarnSlot`](#barnslot) | — | 仓库里的一摞货。分摞键 =（作物、品质、冻结加价）：加价是每单位的绝对金额， 不同加价的货必须分摞，否则加价会被同摞的其他单位稀释。 |
| [`BibleEntry`](#bibleentry) | `BibleHandle` | 图鉴条目状态。 |
| [`Building`](#building) | — | 已建成的建筑。占地原点取自 [`GridPosition`](state.md#gridposition)，宽高取自建筑定义，不在组件里重复存。 |
| [`BuildingSite`](#buildingsite) | — | 在建工地：到 [`BuildingSite.FinishTick`](state.md#buildingsite) 时转为 [`Building`](state.md#building)。 |
| [`CharacterState`](#characterstate) | `CharacterHandle` | 角色状态。 |
| [`ContestState`](#conteststate) | `ContestHandle` | 评鉴状态。 |
| [`Crop`](#crop) | — | 一株作物。生长进度只有一份：[`Crop.StageProgress`](state.md#crop) 以 [`RuleUnits.ProgressPerTick`](api.md#ruleunits) 为单位，工量与自然生长共用。 |
| [`DelayedEventState`](#delayedeventstate) | — | 一条已排期的延迟事件。 |
| [`DeliveryOrder`](#deliveryorder) | 单例 | 当前的顾客订单（单例）。 |
| [`EventLogEntry`](#eventlogentry) | — | 事件日志的一条记录。 |
| [`EventState`](#eventstate) | 单例 | 月度事件状态（单例）。 |
| [`FactoryJob`](#factoryjob) | — | 加工厂的作业：开工即扣原料，到 [`FactoryJob.EndTick`](state.md#factoryjob) 时成品入仓。 |
| [`FieldWork`](#fieldwork) | — | 地块作业占位：同一地块同一时刻只允许一个工人。 |
| [`GatherNode`](#gathernode) | `NodeHandle` | 采集点的当前状态。 |
| [`GridPosition`](#gridposition) | — | 格坐标：x 向右、y 向下，原点在左上角。 |
| [`InvestmentState`](#investmentstate) | `InvestmentHandle` | 投资状态。 |
| [`ItemStack`](#itemstack) | — | 道具库存的一摞。 |
| [`LandParcelState`](#landparcelstate) | `LandHandle` | 待售土地的购买状态。 |
| [`LicenseState`](#licensestate) | `LicenseHandle` | 执照状态。 |
| [`MonthlyFinance`](#monthlyfinance) | 单例 | 月度财务结算记录（单例）。 |
| [`ObstacleState`](#obstaclestate) | `LandHandle` | 山石清理状态。 |
| [`Pest`](#pest) | — | 地块上的虫害状态。 |
| [`PlaceState`](#placestate) | `PlaceHandle` | 场所状态。 |
| [`PlotPlan`](#plotplan) | — | 地块的种植计划与派工。 |
| [`RankingCropState`](#rankingcropstate) | `RankingHandle` | 作物产量榜状态。 |
| [`RankingFarmBest`](#rankingfarmbest) | `RankingHandle` | 农场榜的历史最佳名次。 |
| [`RankingState`](#rankingstate) | 单例 | 农场价值分的历史记录（单例）。 |
| [`RequestProgress`](#requestprogress) | — | 委托里一项需求的交付进度。 |
| [`RequestState`](#requeststate) | `RequestHandle` | 委托状态。 |
| [`ResearchState`](#researchstate) | `ResearchHandle` | 研究状态。 |
| [`SimClock`](#simclock) | 单例 | 模拟时钟（单例）：游戏里唯一的逻辑时间。 |
| [`SkillGrant`](#skillgrant) | `SkillHandle` | 已拥有的技能。 |
| [`SkillOffer`](#skilloffer) | `Slot` | 技能商店货架上的一个槽位。 |
| [`SkillShopState`](#skillshopstate) | 单例 | 技能商店状态（单例）。 |
| [`Soil`](#soil) | — | 土壤：可耕种地块的耕作状态。 |
| [`StoryState`](#storystate) | `StoryHandle` | 剧情进度。 |
| [`Tile`](#tile) | — | 地块外观与通行属性。地图上只有「有特殊含义」的格才有 Tile 实体： 道路、耕地、山石、水塘；没有 Tile 实体的格是普通草地。 |
| [`TourState`](#tourstate) | `TourHandle` | 观光点状态。 |
| [`TourismState`](#tourismstate) | 单例 | 观光门票结算状态（单例）。 |
| [`Vehicle`](#vehicle) | — | 车辆：收获时装车，把货运到谷仓门卸货后返回车库。 |
| [`Visitor`](#visitor) | — | 一位在园的游客。 |
| [`VisitorState`](#visitorstate) | 单例 | 游客统计（单例）。 |
| [`Wallet`](#wallet) | 单例 | 钱包（单例）。 |
| [`WeatherState`](#weatherstate) | 单例 | 周天气状态（单例）。 |
| [`Worker`](#worker) | — | 工人。位置存在自身（[`Worker.GridX`](state.md#worker)/[`Worker.GridY`](state.md#worker)），不挂 [`GridPosition`](state.md#gridposition)，避免一个实体出现两份坐标真值。 |

| 枚举 | 说明 |
|---|---|
| `ContestPhase` | 评鉴阶段。 |
| `DeliveryPhase` | 交货订单阶段。 |
| `PlacePhase` | 场所阶段。 |
| `RequestPhase` | 委托阶段。 |
| `TileKind` | 地块类型。 |
| `TourPhase` | 观光点阶段。 |
| `VehiclePhase` | 车辆状态。 |
| `WorkKind` | 工人的作业类型。 |
| `WorkerActivity` | 工人的行为状态。 |

## 详情

### 核心：时钟、钱包与格

#### `SimClock`

```csharp
public struct SimClock : IComponent
```

模拟时钟（单例）：游戏里唯一的逻辑时间。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Tick` | `long` | 当前绝对 tick。 |
| `EventSeq` | `long` | 事件与日志的单调序号（每次分配后加 1）。 |

#### `Wallet`

```csharp
public struct Wallet : IComponent
```

钱包（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Gold` | `long` | 金币余额；可以为负（拆除费等支出允许透支）。 |

#### `GridPosition`

```csharp
public struct GridPosition : IComponent
```

格坐标：x 向右、y 向下，原点在左上角。

| 字段 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 列。 |
| `Y` | `int` | 行。 |

#### `TileKind`

地块类型。

| 成员 | 值 | 说明 |
|---|---|---|
| `Grass` | 0 | 草地。 |
| `Tilled` | 1 | 耕地。 |
| `Water` | 2 | 水面。 |
| `Road` | 3 | 道路。 |

#### `Tile`

```csharp
public struct Tile : IComponent
```

地块外观与通行属性。地图上只有「有特殊含义」的格才有 Tile 实体：
道路、耕地、山石、水塘；没有 Tile 实体的格是普通草地。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Kind` | `TileKind` | 地块类型。 |
| `Blocked` | `bool` | 是否不可通行（山石、水塘）。 |

### 世界：天气、月度事件与财务

#### `WeatherState`

```csharp
public struct WeatherState : IComponent
```

周天气状态（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastWeekIndex` | `long` | 上次结算到的绝对周序号；-1 表示从未结算。 |
| `WeatherHandle` | `int` | 本周天气句柄；-1 表示没有。 |
| `DisasterHandle` | `int` | 本周灾害对应的天气句柄；-1 表示没有灾害。 |
| `LastDisasterWeek` | `long` | 最近一次灾害的绝对周序号；-1 表示从未发生。 |
| `LastDisasterKills` | `int` | 最近一次灾害清掉的作物数。 |

#### `EventState`

```csharp
public struct EventState : IComponent
```

月度事件状态（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastEventMonth` | `int` | 上次结算到的月序号；-1 表示从未结算。 |
| `LastEventHandle` | `int` | 最近一次触发的事件句柄；-1 表示从未触发。 |

#### `MonthlyFinance`

```csharp
public struct MonthlyFinance : IComponent
```

月度财务结算记录（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastSettledMonth` | `int` | 上次结算到的月序号；-1 表示从未结算。 |
| `LastWages` | `long` | 上次结算的工资总额。 |
| `LastUpkeep` | `long` | 上次结算的维护费总额。 |
| `LastUnpaid` | `long` | 上次结算时因余额不足未扣的金额。 |
| `LastGoldBefore` | `long` | 上次结算前的余额。 |
| `LastGoldAfter` | `long` | 上次结算后的余额。 |

### 田地与作物

#### `Soil`

```csharp
public struct Soil : IComponent
```

土壤：可耕种地块的耕作状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Fallowed` | `bool` | 是否撂荒（撂荒期间不接活、不可播种）。 |
| `FertilityBp` | `int` | 肥力（万分比）。 |
| `LargeBlockPercent` | `int` | 大地块产量加成（百分比）。 |
| `TilledTick` | `long` | 开垦时的 tick。 |

#### `Crop`

```csharp
public struct Crop : IComponent
```

一株作物。生长进度只有一份：[`Crop.StageProgress`](state.md#crop) 以
[`RuleUnits.ProgressPerTick`](api.md#ruleunits) 为单位，工量与自然生长共用。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CropHandle` | `int` | 作物句柄。 |
| `PlantedTick` | `long` | 播种时的 tick。 |
| `Stage` | `int` | 当前生长阶段（0..阶段数-1）。 |
| `StageProgress` | `long` | 当前阶段已完成的进度。 |
| `Mature` | `bool` | 是否成熟。 |
| `Harvests` | `int` | 本株已收获次数（连作作物据此回到第 0 阶段）。 |
| `Water` | `int` | 水分。 |
| `WateredFromTick` | `long` | 浇水窗口起点 tick。 |
| `WateredUntilTick` | `long` | 浇水窗口终点 tick（不含）。 |
| `DryTicks` | `int` | 连续干旱累计的 tick。 |
| `FloodTicks` | `int` | 连续涝害累计的 tick。 |
| `BonusPrice` | `int` | 道具叠加的售价加价（金额）。 |
| `BonusPriceAge` | `int` | 售价加价的衰减计时（tick）。 |
| `BonusQuantity` | `int` | 道具叠加的产量加成（单位）。 |
| `BonusQuantityAge` | `int` | 产量加成的衰减计时（tick）。 |

#### `Pest`

```csharp
public struct Pest : IComponent
```

地块上的虫害状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `PestHandle` | `int` | 害虫句柄；-1 表示当天已判定但没有匹配的害虫。 |
| `SinceDay` | `int` | 虫害开始的游戏日序号。 |
| `LastRollDay` | `int` | 最近一次判定的游戏日序号。 |

#### `PlotPlan`

```csharp
public struct PlotPlan : IComponent
```

地块的种植计划与派工。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CropHandle` | `int` | 计划播种的作物句柄；-1 表示未指定。 |
| `Enabled` | `bool` | 计划是否启用。 |
| `PreferredWorker` | `EntityId` | 指定负责的工人；[`EntityId.None`](api.md#entityid) 表示不限定。 |

#### `FieldWork`

```csharp
public struct FieldWork : IComponent
```

地块作业占位：同一地块同一时刻只允许一个工人。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 占用该地块的工人；[`EntityId.None`](api.md#entityid) 表示空闲。 |

#### `WorkKind`

工人的作业类型。

| 成员 | 值 | 说明 |
|---|---|---|
| `None` | 0 | 没有作业。 |
| `Sow` | 1 | 播种。 |
| `Grow` | 2 | 打理当前生长阶段。 |
| `Harvest` | 3 | 收获。 |

### 工人

#### `WorkerActivity`

工人的行为状态。

| 成员 | 值 | 说明 |
|---|---|---|
| `Idle` | 0 | 空闲。 |
| `Working` | 1 | 正在作业。 |
| `Resting` | 2 | 正在休息。 |
| `Moving` | 3 | 正在走向作业地块。 |

#### `Worker`

```csharp
public struct Worker : IComponent
```

工人。位置存在自身（[`Worker.GridX`](state.md#worker)/[`Worker.GridY`](state.md#worker)），不挂
[`GridPosition`](state.md#gridposition)，避免一个实体出现两份坐标真值。

| 字段 | 类型 | 说明 |
|---|---|---|
| `WorkerHandle` | `int` | 工人模板句柄。 |
| `Power` | `int` | 力量（0..999）。 |
| `Brain` | `int` | 脑力（0..999）。 |
| `Satisfaction` | `int` | 满意度（0..100）。 |
| `Stamina` | `int` | 当前体力。 |
| `StaminaMax` | `int` | 体力上限。 |
| `Activity` | `WorkerActivity` | 行为状态。 |
| `Plot` | `EntityId` | 当前作业地块；[`EntityId.None`](api.md#entityid) 表示没有。 |
| `Task` | `WorkKind` | 当前作业类型。 |
| `WorkDone` | `long` | 当前任务已完成的进度（打理任务下与作物阶段进度同步）。 |
| `WorkRequired` | `long` | 当前任务需要的总进度。 |
| `StaminaCounter` | `int` | 距离上次扣体力的 tick 计数。 |
| `GridX` | `int` | 所在列；-1 表示未定位。 |
| `GridY` | `int` | 所在行；-1 表示未定位。 |
| `LastLunchDay` | `long` | 上次吃午饭的游戏日序号；-1 表示还没吃过。 |
| `LunchHandle` | `int` | 上次吃的菜单句柄；-1 表示没有。 |
| `EquipmentHandle` | `int` | 装备句柄；-1 表示没有装备。 |
| `WorkBonusBp` | `int` | 装备提供的工量加成（万分比）。 |

### 建筑

#### `Building`

```csharp
public struct Building : IComponent
```

已建成的建筑。占地原点取自 [`GridPosition`](state.md#gridposition)，宽高取自建筑定义，不在组件里重复存。

| 字段 | 类型 | 说明 |
|---|---|---|
| `BuildingHandle` | `int` | 建筑句柄。 |

#### `BuildingSite`

```csharp
public struct BuildingSite : IComponent
```

在建工地：到 [`BuildingSite.FinishTick`](state.md#buildingsite) 时转为 [`Building`](state.md#building)。

| 字段 | 类型 | 说明 |
|---|---|---|
| `BuildingHandle` | `int` | 建筑句柄。 |
| `FinishTick` | `long` | 完工 tick。 |

### 仓库与道具

#### `BarnSlot`

```csharp
public struct BarnSlot : IComponent
```

仓库里的一摞货。分摞键 =（作物、品质、冻结加价）：加价是每单位的绝对金额，
不同加价的货必须分摞，否则加价会被同摞的其他单位稀释。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CropHandle` | `int` | 作物句柄。 |
| `Units` | `int` | 单位数（恒大于 0；空摞会被销毁）。 |
| `Quality` | `int` | 品质（0..4）。 |
| `PriceBonus` | `int` | 收获时冻结的每单位加价（金额）；0 表示没有。 |

#### `ItemStack`

```csharp
public struct ItemStack : IComponent
```

道具库存的一摞。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ItemHandle` | `int` | 道具句柄。 |
| `Units` | `int` | 持有数（恒大于 0；空摞会被销毁）。 |

### 加工、畜牧、采集与车辆

#### `FactoryJob`

```csharp
public struct FactoryJob : IComponent
```

加工厂的作业：开工即扣原料，到 [`FactoryJob.EndTick`](state.md#factoryjob) 时成品入仓。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RecipeHandle` | `int` | 加工配方句柄。 |
| `StartTick` | `long` | 开工 tick。 |
| `EndTick` | `long` | 完工 tick。 |
| `Done` | `bool` | 成品是否已入仓。 |
| `Quality` | `int` | 成品品质（0..4）。 |

#### `Animal`

```csharp
public struct Animal : IComponent
```

一头动物。

| 字段 | 类型 | 说明 |
|---|---|---|
| `AnimalHandle` | `int` | 动物句柄。 |
| `FeedCycles` | `int` | 喂食状态：-1 不需要喂食；0 饥饿（停产）；大于 0 为还能产出多少次。 |
| `MatureTick` | `long` | 长成的 tick。 |
| `NextProduceTick` | `long` | 下次产出的 tick。 |

#### `GatherNode`

```csharp
public struct GatherNode : IComponent, IKeyedComponent
```

采集点的当前状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `NodeHandle` | `int` | 采集点句柄。 |
| `Remaining` | `int` | 本轮剩余可采次数。 |
| `RegrowTick` | `long` | 采空后补满的 tick。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `VehiclePhase`

车辆状态。

| 成员 | 值 | 说明 |
|---|---|---|
| `Idle` | 0 | 空闲，停在车库。 |
| `ToPickup` | 1 | 已装货，开去接收获的工人。 |
| `ToBarn` | 2 | 载货开往谷仓。 |
| `Returning` | 3 | 卸完货开回车库。 |

#### `Vehicle`

```csharp
public struct Vehicle : IComponent
```

车辆：收获时装车，把货运到谷仓门卸货后返回车库。

| 字段 | 类型 | 说明 |
|---|---|---|
| `VehicleHandle` | `int` | 车辆句柄。 |
| `Level` | `int` | 当前等级（从 1 起）。 |
| `Phase` | `VehiclePhase` | 状态。 |
| `GridX` | `int` | 所在列；-1 表示未定位。 |
| `GridY` | `int` | 所在行；-1 表示未定位。 |
| `HomeX` | `int` | 车库列。 |
| `HomeY` | `int` | 车库行。 |
| `TargetX` | `int` | 当前目标列。 |
| `TargetY` | `int` | 当前目标行。 |
| `CargoCropHandle` | `int` | 车载作物的句柄；-1 表示空车。 |
| `CargoUnits` | `int` | 车载单位数。 |
| `CargoQuality` | `int` | 车载货物的品质。 |
| `CargoPriceBonus` | `int` | 车载货物的冻结加价。 |
| `MoveCreditBp` | `int` | 移动速度的累进余量（万分比）。 |

### 执照、研究、土地、图鉴、技能、评鉴、委托、剧情、场所、观光、角色与投资

#### `LicenseState`

```csharp
public struct LicenseState : IComponent, IKeyedComponent
```

执照状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LicenseHandle` | `int` | 执照句柄。 |
| `Unlocked` | `bool` | 是否已解锁。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `ResearchState`

```csharp
public struct ResearchState : IComponent, IKeyedComponent
```

研究状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ResearchHandle` | `int` | 研究句柄。 |
| `Unlocked` | `bool` | 是否已完成。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `LandParcelState`

```csharp
public struct LandParcelState : IComponent, IKeyedComponent
```

待售土地的购买状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LandHandle` | `int` | 土地句柄。 |
| `Purchased` | `bool` | 是否已购买。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `ObstacleState`

```csharp
public struct ObstacleState : IComponent, IKeyedComponent
```

山石清理状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LandHandle` | `int` | 土地句柄。 |
| `Cleared` | `bool` | 是否已清理。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `BibleEntry`

```csharp
public struct BibleEntry : IComponent, IKeyedComponent
```

图鉴条目状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `BibleHandle` | `int` | 图鉴句柄。 |
| `Discovered` | `bool` | 是否已发现。 |
| `Count` | `int` | 累计次数。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `ContestPhase`

评鉴阶段。

| 成员 | 值 | 说明 |
|---|---|---|
| `Hidden` | 0 | 未开放。 |
| `Open` | 1 | 本月开放，可报名。 |
| `Entered` | 2 | 已报名，可提交作品。 |
| `Judged` | 3 | 本月已评分。 |

#### `ContestState`

```csharp
public struct ContestState : IComponent, IKeyedComponent
```

评鉴状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ContestHandle` | `int` | 评鉴句柄。 |
| `Phase` | `ContestPhase` | 阶段。 |
| `LastMonthIndex` | `int` | 最近一次对齐的月序号。 |
| `EnteredTick` | `long` | 报名 tick。 |
| `Score` | `int` | 本月得分。 |
| `Quality` | `int` | 本月参赛作物的平均品质。 |
| `PrizeGold` | `long` | 本月奖金。 |
| `Rank` | `int` | 本月名次（1 = 第一）。 |
| `RivalCount` | `int` | 电脑参赛者数。 |
| `Won` | `bool` | 是否曾夺冠（夺冠加价与加成为永久开关）。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `RequestPhase`

委托阶段。

| 成员 | 值 | 说明 |
|---|---|---|
| `Hidden` | 0 | 未上架。 |
| `Available` | 1 | 已上架，可接单。 |
| `Accepted` | 2 | 已接单。 |
| `Finished` | 3 | 已完成。 |
| `Expired` | 4 | 已过期。 |

#### `RequestState`

```csharp
public struct RequestState : IComponent, IKeyedComponent
```

委托状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |
| `Phase` | `RequestPhase` | 阶段。 |
| `AcceptedTick` | `long` | 接单 tick。 |
| `DeadlineTick` | `long` | 截止 tick。 |
| `IsNew` | `bool` | 是否尚未被玩家看过（界面用来提示新委托）。 |
| `ClosedTick` | `long` | 结束（完成或过期）的 tick。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `RequestProgress`

```csharp
public struct RequestProgress : IComponent, IPairKeyedComponent
```

委托里一项需求的交付进度。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |
| `CropHandle` | `int` | 作物句柄。 |
| `Required` | `int` | 需求数量。 |
| `Delivered` | `int` | 已交付数量。 |
| `KeyA` | `int` | 第一键（见 `IPairKeyedComponent`）。 |
| `KeyB` | `int` | 第二键（见 `IPairKeyedComponent`）。 |

#### `StoryState`

```csharp
public struct StoryState : IComponent, IKeyedComponent
```

剧情进度。

| 字段 | 类型 | 说明 |
|---|---|---|
| `StoryHandle` | `int` | 剧情句柄。 |
| `Resolved` | `bool` | 是否已结束。 |
| `NodeIndex` | `int` | 当前所在节点下标；0 为根层，n ≥ 1 表示 `StoryDef.Nodes` 的第 n-1 项。 |
| `ChoiceIndex` | `int` | 最近一次选择的选项下标；-1 表示还没选过。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `PlacePhase`

场所阶段。

| 成员 | 值 | 说明 |
|---|---|---|
| `Unopened` | 0 | 未开放。 |
| `Available` | 1 | 开放条件已满足，可以开放。 |
| `Opened` | 2 | 已开放。 |

#### `PlaceState`

```csharp
public struct PlaceState : IComponent, IKeyedComponent
```

场所状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `PlaceHandle` | `int` | 场所句柄。 |
| `Phase` | `PlacePhase` | 阶段。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `TourPhase`

观光点阶段。

| 成员 | 值 | 说明 |
|---|---|---|
| `Unfound` | 0 | 未发现。 |
| `Found` | 1 | 已发现。 |
| `Finished` | 2 | 已执行过。 |

#### `TourState`

```csharp
public struct TourState : IComponent, IKeyedComponent
```

观光点状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `TourHandle` | `int` | 观光点句柄。 |
| `Phase` | `TourPhase` | 阶段。 |
| `ExecNum` | `int` | 已执行次数。 |
| `BestScore` | `int` | 历史最佳评分。 |
| `LastExecMonth` | `int` | 最近一次执行的月序号；-1 表示从未执行。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `CharacterState`

```csharp
public struct CharacterState : IComponent, IKeyedComponent
```

角色状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CharacterHandle` | `int` | 角色句柄。 |
| `Discovered` | `bool` | 是否已发现。 |
| `Satisfaction` | `int` | 级内满意度进度（0..99）。 |
| `SatisfactionNum` | `int` | 满足等级（0..99）。 |
| `ComeNum` | `int` | 累计到访次数。 |
| `LastComeDay` | `long` | 上次到访的游戏日序号；-1 表示从未到访。 |
| `Stamina` | `int` | 当前体力。 |
| `Power` | `int` | 当前力量。 |
| `Brain` | `int` | 当前脑力。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `InvestmentState`

```csharp
public struct InvestmentState : IComponent, IKeyedComponent
```

投资状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `InvestmentHandle` | `int` | 投资句柄。 |
| `Invested` | `bool` | 是否已入股。 |
| `ExecCount` | `int` | 累计入股次数（份额）。 |
| `LastPaidMonth` | `int` | 上次结清分红的月序号；-1 表示从未结清。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `SkillGrant`

```csharp
public struct SkillGrant : IComponent, IKeyedComponent
```

已拥有的技能。

| 字段 | 类型 | 说明 |
|---|---|---|
| `SkillHandle` | `int` | 技能句柄。 |
| `AcquiredTick` | `long` | 获得时的 tick。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `SkillShopState`

```csharp
public struct SkillShopState : IComponent
```

技能商店状态（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `NextRefreshTick` | `long` | 下次自动刷新的绝对 tick。 |
| `RefreshCount` | `long` | 已刷新次数（确定性抽取的种子）。 |

#### `SkillOffer`

```csharp
public struct SkillOffer : IComponent, IKeyedComponent
```

技能商店货架上的一个槽位。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Slot` | `int` | 槽位下标（从 0 起）。 |
| `SkillHandle` | `int` | 槽位上的技能句柄；-1 表示空槽。 |
| `Price` | `long` | 售价（上架时锁定）。 |
| `Sold` | `bool` | 是否已售出；售出后保持到下一次刷新。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

### 交货、游客、日志与延迟事件

#### `DeliveryPhase`

交货订单阶段。

| 成员 | 值 | 说明 |
|---|---|---|
| `None` | 0 | 没有订单。 |
| `Available` | 1 | 待交货。 |
| `Fulfilled` | 2 | 已交货。 |
| `Expired` | 3 | 已过期。 |

#### `DeliveryOrder`

```csharp
public struct DeliveryOrder : IComponent
```

当前的顾客订单（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CustomerHandle` | `int` | 顾客句柄；-1 表示没有订单。 |
| `DayIndex` | `long` | 订单所属的游戏日序号；-1 表示还没有生成过订单。 |
| `Phase` | `DeliveryPhase` | 阶段。 |
| `Required` | `int` | 需求数量。 |
| `PaidGold` | `long` | 交货所得金币。 |

#### `Visitor`

```csharp
public struct Visitor : IComponent
```

一位在园的游客。

| 字段 | 类型 | 说明 |
|---|---|---|
| `VisitorIndex` | `int` | 当天的到访序号。 |
| `ArrivedTick` | `long` | 入园 tick。 |
| `LeaveTick` | `long` | 离园 tick。 |
| `SpentGold` | `long` | 本次消费金额。 |
| `GoodsCropHandle` | `int` | 买走的作物句柄；-1 表示没有买。 |
| `GoodsUnits` | `int` | 买走的单位数。 |
| `GridX` | `int` | 所在列。 |
| `GridY` | `int` | 所在行。 |
| `QueueIndex` | `int` | 队列位置。 |
| `Satisfaction` | `int` | 入园时的满意度（0..100）。 |

#### `VisitorState`

```csharp
public struct VisitorState : IComponent
```

游客统计（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastSeenDay` | `long` | 上次推进到的游戏日序号；-1 表示从未推进。 |
| `LastArrivalDay` | `long` | 上次开园的游戏日序号；-1 表示从未开园。 |
| `TodayArrivals` | `int` | 今日到访人数。 |
| `TodaySpent` | `long` | 今日消费金额。 |
| `TotalArrivals` | `long` | 累计到访人次。 |
| `TotalSpent` | `long` | 累计消费金额。 |
| `SatisfactionSamples` | `int` | 满意度样本数。 |
| `TotalSatisfaction` | `long` | 满意度样本合计。 |

#### `TourismState`

```csharp
public struct TourismState : IComponent
```

观光门票结算状态（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastPaidMonth` | `int` | 上次结算门票的月序号；-1 表示从未结算。 |

#### `EventLogEntry`

```csharp
public struct EventLogEntry : IComponent
```

事件日志的一条记录。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LogHandle` | `int` | 日志模板句柄。 |
| `DayIndex` | `long` | 写入时的游戏日序号。 |
| `Seq` | `long` | 全局序号（越大越新）。 |
| `Value` | `long` | 模板里的数值占位。 |

#### `DelayedEventState`

```csharp
public struct DelayedEventState : IComponent
```

一条已排期的延迟事件。

| 字段 | 类型 | 说明 |
|---|---|---|
| `DelayHandle` | `int` | 延迟事件句柄。 |
| `FireTick` | `long` | 触发 tick。 |

### 排行榜

#### `RankingState`

```csharp
public struct RankingState : IComponent
```

农场价值分的历史记录（单例）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LastYearIndex` | `int` | 最近一次对齐的年序号；-1 表示从未对齐。 |
| `BestScore` | `long` | 历史最佳价值分。 |
| `BestYearIndex` | `int` | 历史最佳所在的年序号；-1 表示没有记录。 |

#### `RankingCropState`

```csharp
public struct RankingCropState : IComponent, IKeyedComponent
```

作物产量榜状态。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RankingHandle` | `int` | 榜单句柄。 |
| `BestRank` | `int` | 历史最佳名次（1..100）。 |
| `BonusFlag` | `int` | 已发放的档位奖励位掩码（1 = 前 30，2 = 前 10，4 = 第一）。 |
| `YearQuantity` | `int` | 本年累计收获量。 |
| `BestYearQuantity` | `int` | 历史最佳年产量。 |
| `LastYearIndex` | `int` | 最近一次对齐的年序号；-1 表示从未对齐。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |

#### `RankingFarmBest`

```csharp
public struct RankingFarmBest : IComponent, IKeyedComponent
```

农场榜的历史最佳名次。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RankingHandle` | `int` | 榜单句柄。 |
| `Best` | `int` | 历史最佳名次（1..999）。 |
| `Key` | `int` | 组件的键（见 `IKeyedComponent`）。 |
