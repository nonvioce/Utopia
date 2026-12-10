# 事件参考

> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。
> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。
> 契约版本：1.0.0。
> 每个事件是一个只读结构体，实现 `ISimEvent`；上层用 `ISimulation.DrainEvents` 取走事件，用模式匹配取出具体类型。
> 所有事件都带 `Tick`（事件发生时的绝对 tick）与 `Seq`（全局序号，从 1 起单调递增）；下表只列事件自己的字段。

## 索引

**时间**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`DayStarted`](#daystarted) | 进入新的一天（同时也是新的一周）。 | `DayIndex` |
| [`MonthStarted`](#monthstarted) | 进入新的一月。 | `MonthIndex` |
| [`YearStarted`](#yearstarted) | 进入新的一年。 | `YearIndex` |
| [`OfflineSettled`](#offlinesettled) | 一次挂机结算完成：只积分了自然生长，日历没有推进。 | `OfflineTicks`、`Matured` |
| [`ClockRolledBack`](#clockrolledback) | 宿主时钟回拨超过容忍度：本次 [`ISimulation.Update`](api.md#isimulation) 没有推进任何 tick。 | `RealElapsedMs` |
| [`SpeedChanged`](#speedchanged) | 模拟加速倍率改变。 | `Speed` |

**天气与作物**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`WeatherChanged`](#weatherchanged) | 本周天气改变。 | `WeatherHandle`、`PreviousWeatherHandle` |
| [`DisasterStarted`](#disasterstarted) | 本周发生灾害。 | `WeatherHandle`、`KilledCrops` |
| [`CropPlanted`](#cropplanted) | 一株作物被种下。 | `Plot`、`CropHandle`、`ByWorker` |
| [`CropStageAdvanced`](#cropstageadvanced) | 一株作物进入下一个生长阶段。 | `Plot`、`CropHandle`、`Stage` |
| [`CropMatured`](#cropmatured) | 一株作物成熟。 | `Plot`、`CropHandle` |
| [`CropWatered`](#cropwatered) | 一株作物的浇水窗口被刷新。 | `Plot`、`CropHandle`、`WateredUntilTick`、`Source` |
| [`CropDied`](#cropdied) | 一株作物死亡并从地块上移除。 | `Plot`、`CropHandle`、`Cause` |
| [`CropHarvested`](#cropharvested) | 一株作物被收获。 | `Plot`、`CropHandle`、`Units`、`Quality`、`PriceBonus`、`ByWorker`、`Vehicle` |
| [`PestAppeared`](#pestappeared) | 地块出现虫害。 | `Plot`、`PestHandle` |
| [`PestCleared`](#pestcleared) | 地块虫害结束。 | `Plot`、`PestHandle` |
| [`PlotFallowed`](#plotfallowed) | 地块进入撂荒。 | `Plot` |
| [`PlotTilled`](#plottilled) | 地块复耕。 | `Plot` |

**工人**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`WorkerHired`](#workerhired) | 雇了一名工人。 | `Worker`、`WorkerHandle` |
| [`WorkerFired`](#workerfired) | 解雇了一名工人。 | `Worker`、`WorkerHandle` |
| [`WorkerTaskStarted`](#workertaskstarted) | 工人接到一项作业并开始干。 | `Worker`、`Plot`、`Task` |
| [`WorkerTaskCompleted`](#workertaskcompleted) | 工人完成了一项作业。 | `Worker`、`Plot`、`Task` |
| [`WorkerAteLunch`](#workeratelunch) | 工人吃了午饭。 | `Worker`、`LunchHandle`、`StaminaGain`、`PowerGain`、`BrainGain`、`SatisfactionGain` |
| [`WorkerEquipmentBought`](#workerequipmentbought) | 工人买了装备。 | `Worker`、`EquipmentHandle` |

**建筑、道路与土地**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`BuildingPlaced`](#buildingplaced) | 放置了一座建筑（开工）。 | `Building`、`BuildingHandle`、`X`、`Y`、`FinishTick` |
| [`BuildingCompleted`](#buildingcompleted) | 一座工地完工，开始提供效果。 | `Building`、`BuildingHandle` |
| [`BuildingDemolished`](#buildingdemolished) | 一座建筑或工地被拆除。 | `BuildingHandle`、`X`、`Y`、`GoldDelta` |
| [`RoadPlaced`](#roadplaced) | 铺了一段路。 | `X`、`Y` |
| [`RoadRemoved`](#roadremoved) | 拆了一段路。 | `X`、`Y`、`GoldDelta` |
| [`LandPurchased`](#landpurchased) | 买下了一块待售土地。 | `LandHandle`、`Plot` |
| [`ObstacleCleared`](#obstaclecleared) | 清理了一块土地上的山石。 | `LandHandle` |

**加工、道具、畜牧、采集与车辆**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`FactoryJobStarted`](#factoryjobstarted) | 加工厂开工。 | `Job`、`RecipeHandle`、`EndTick` |
| [`FactoryJobCompleted`](#factoryjobcompleted) | 加工成品入仓。 | `Job`、`RecipeHandle`、`CropHandle`、`Units`、`Quality` |
| [`Combined`](#combined) | 完成一次组合配方。 | `RecipeHandle`、`CropHandle`、`Units`、`Quality` |
| [`ItemBought`](#itembought) | 买了一件道具。 | `ItemHandle`、`Units` |
| [`ItemUsed`](#itemused) | 使用了一件道具。 | `ItemHandle`、`Plot`、`AffectedPlots` |
| [`AnimalBought`](#animalbought) | 买了一头动物。 | `Animal`、`AnimalHandle` |
| [`AnimalsFed`](#animalsfed) | 给动物喂了食。 | `AnimalHandle`、`Animals`、`FeedUnits` |
| [`AnimalProduced`](#animalproduced) | 动物产出并入仓。 | `AnimalHandle`、`CropHandle`、`Units`、`Quality` |
| [`Gathered`](#gathered) | 在采集点采了一次。 | `NodeHandle`、`CropHandle`、`Units`、`Gold` |
| [`VehicleBought`](#vehiclebought) | 买了一辆车。 | `Vehicle`、`VehicleHandle` |
| [`VehicleUpgraded`](#vehicleupgraded) | 升级了一辆车。 | `Vehicle`、`Level` |
| [`VehicleLoaded`](#vehicleloaded) | 收获的货物装上了车。 | `Vehicle`、`CropHandle`、`Units`、`Quality`、`PriceBonus` |
| [`VehicleUnloaded`](#vehicleunloaded) | 车把货物卸进了谷仓。 | `Vehicle`、`CropHandle`、`Units` |
| [`CropSold`](#cropsold) | 按标价直接卖出了作物。 | `CropHandle`、`Units`、`Gold` |

**执照、研究、技能、图鉴、角色与观光**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`LicensePurchased`](#licensepurchased) | 解锁了一张执照。 | `LicenseHandle` |
| [`ResearchPurchased`](#researchpurchased) | 完成了一项研究。 | `ResearchHandle` |
| [`PlaceOpened`](#placeopened) | 开放了一处场所。 | `PlaceHandle` |
| [`InvestmentPurchased`](#investmentpurchased) | 入股了一家公司。 | `InvestmentHandle`、`Shares`、`Cost` |
| [`InvestmentDividendPaid`](#investmentdividendpaid) | 收到一笔投资分红。 | `InvestmentHandle`、`MonthIndex`、`Gold` |
| [`BibleDiscovered`](#biblediscovered) | 登记了一次图鉴发现。 | `BibleHandle`、`FirstTime`、`Count` |
| [`SkillGranted`](#skillgranted) | 获得了一项技能。 | `SkillHandle`、`Paid`、`Price` |
| [`SkillShopRefreshed`](#skillshoprefreshed) | 技能商店的货架刷新了。 | `Paid`、`Cost`、`Offers` |
| [`CharacterDiscovered`](#characterdiscovered) | 首次发现一名角色。 | `CharacterHandle` |
| [`CharacterVisited`](#charactervisited) | 一名角色到访。 | `CharacterHandle`、`SatisfactionGain`、`Level` |
| [`TourDiscovered`](#tourdiscovered) | 发现了一个观光点。 | `TourHandle` |
| [`TourExecuted`](#tourexecuted) | 执行了一次观光。 | `TourHandle`、`Score`、`Gold`、`ResearchPoints`、`ItemHandle`、`ItemUnits` |

**委托、评鉴、交货与剧情**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`DeliveryOrderCreated`](#deliveryordercreated) | 生成了一张顾客订单。 | `CustomerHandle`、`CropHandle`、`Units` |
| [`DeliveryOrderExpired`](#deliveryorderexpired) | 顾客订单过期。 | `CustomerHandle` |
| [`DeliveryOrderFulfilled`](#deliveryorderfulfilled) | 顾客订单已交付。 | `CustomerHandle`、`CropHandle`、`Units`、`Gold` |
| [`RequestAppeared`](#requestappeared) | 一条委托上架。 | `RequestHandle` |
| [`RequestAccepted`](#requestaccepted) | 接下了一条委托。 | `RequestHandle`、`DeadlineTick` |
| [`RequestDelivered`](#requestdelivered) | 向委托交付了一批作物。 | `RequestHandle`、`CropHandle`、`Units` |
| [`RequestCompleted`](#requestcompleted) | 委托交齐并结算奖励。 | `RequestHandle`、`RewardGold` |
| [`RequestExpired`](#requestexpired) | 委托过期。 | `RequestHandle` |
| [`ContestOpened`](#contestopened) | 评鉴本月开放。 | `ContestHandle` |
| [`ContestEntered`](#contestentered) | 报名参加评鉴。 | `ContestHandle`、`Fee` |
| [`ContestJudged`](#contestjudged) | 评鉴作品已评分。 | `ContestHandle`、`Score`、`Quality`、`Rank`、`PrizeGold`、`RivalCount`、`Won` |
| [`StoryAvailable`](#storyavailable) | 一条剧情到了出现月份。 | `StoryHandle` |
| [`StoryChoiceMade`](#storychoicemade) | 在剧情节点上做出了选择。 | `StoryHandle`、`NodeIndex`、`ChoiceIndex`、`Reward` |
| [`StoryResolved`](#storyresolved) | 剧情结束。 | `StoryHandle` |

**经济、排行、游客、日志与 mod**

| 事件 | 何时发布 | 字段 |
|---|---|---|
| [`MonthlyFinanceSettled`](#monthlyfinancesettled) | 月末财务结算。 | `MonthIndex`、`Wages`、`Upkeep`、`Unpaid`、`GoldBefore`、`GoldAfter` |
| [`TourismIncomePaid`](#tourismincomepaid) | 结算了一个月的观光门票。 | `MonthIndex`、`Visitors`、`Gold` |
| [`MonthlyEventTriggered`](#monthlyeventtriggered) | 触发了一次月度事件。 | `EventHandle`、`Reward` |
| [`DelayedEventFired`](#delayedeventfired) | 一条延迟事件到期。 | `DelayHandle`、`Reward` |
| [`RankingCropSettled`](#rankingcropsettled) | 作物产量榜年度结算。 | `RankingHandle`、`Rank`、`BestRank`、`BonusGold` |
| [`RankingFarmImproved`](#rankingfarmimproved) | 农场榜名次刷新。 | `RankingHandle`、`Rank`、`BestRank`、`BonusGold` |
| [`FarmScoreSettled`](#farmscoresettled) | 农场价值分年度结算。 | `YearIndex`、`Score`、`Rank`、`BestScore`、`TotalRanked` |
| [`VisitorArrived`](#visitorarrived) | 一名游客入园。 | `Visitor`、`VisitorIndex`、`Satisfaction` |
| [`VisitorPurchased`](#visitorpurchased) | 一名游客买了东西。 | `Visitor`、`CropHandle`、`Units`、`Gold` |
| [`VisitorDeparted`](#visitordeparted) | 一名游客离园。 | `Visitor`、`SpentGold` |
| [`EventLogAppended`](#eventlogappended) | 事件日志追加了一条记录。 | `LogHandle`、`Value` |
| [`ModGoldChanged`](#modgoldchanged) | mod 系统改了金币。 | `SystemId`、`GoldDelta` |
| [`ModEntityDestroyed`](#modentitydestroyed) | mod 系统销毁了一个实体。 | `SystemId`、`Entity` |
| [`ModSystemDisabled`](#modsystemdisabled) | 一个 mod 系统因运行期故障被永久禁用。 | `SystemId`、`Reason` |

## 详情

### 时间

#### `DayStarted`

```csharp
public readonly record struct DayStarted(long Tick, long Seq, long DayIndex) : ISimEvent;
```

进入新的一天（同时也是新的一周）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `DayIndex` | `long` | 绝对日序号。 |

#### `MonthStarted`

```csharp
public readonly record struct MonthStarted(long Tick, long Seq, int MonthIndex) : ISimEvent;
```

进入新的一月。

| 字段 | 类型 | 说明 |
|---|---|---|
| `MonthIndex` | `int` | 绝对月序号。 |

#### `YearStarted`

```csharp
public readonly record struct YearStarted(long Tick, long Seq, int YearIndex) : ISimEvent;
```

进入新的一年。

| 字段 | 类型 | 说明 |
|---|---|---|
| `YearIndex` | `int` | 绝对年序号。 |

#### `OfflineSettled`

```csharp
public readonly record struct OfflineSettled(long Tick, long Seq, long OfflineTicks, int Matured) : ISimEvent;
```

一次挂机结算完成：只积分了自然生长，日历没有推进。

| 字段 | 类型 | 说明 |
|---|---|---|
| `OfflineTicks` | `long` | 折算出的 tick 数（已按封顶值截断）。 |
| `Matured` | `int` | 期间成熟的作物株数。 |

#### `ClockRolledBack`

```csharp
public readonly record struct ClockRolledBack(long Tick, long Seq, long RealElapsedMs) : ISimEvent;
```

宿主时钟回拨超过容忍度：本次 [`ISimulation.Update`](api.md#isimulation) 没有推进任何 tick。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RealElapsedMs` | `long` | 负的经过毫秒数。 |

#### `SpeedChanged`

```csharp
public readonly record struct SpeedChanged(long Tick, long Seq, int Speed) : ISimEvent;
```

模拟加速倍率改变。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Speed` | `int` | 新的倍率。 |

### 天气与作物

#### `WeatherChanged`

```csharp
public readonly record struct WeatherChanged(long Tick, long Seq, int WeatherHandle, int PreviousWeatherHandle) : ISimEvent;
```

本周天气改变。

| 字段 | 类型 | 说明 |
|---|---|---|
| `WeatherHandle` | `int` | 新的天气句柄；-1 表示没有配置。 |
| `PreviousWeatherHandle` | `int` | 上一周的天气句柄；-1 表示没有。 |

#### `DisasterStarted`

```csharp
public readonly record struct DisasterStarted(long Tick, long Seq, int WeatherHandle, int KilledCrops) : ISimEvent;
```

本周发生灾害。

| 字段 | 类型 | 说明 |
|---|---|---|
| `WeatherHandle` | `int` | 灾害对应的天气句柄。 |
| `KilledCrops` | `int` | 被灾害清除的作物株数。 |

#### `CropPlanted`

```csharp
public readonly record struct CropPlanted(long Tick, long Seq, EntityId Plot, int CropHandle, bool ByWorker) : ISimEvent;
```

一株作物被种下。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |
| `ByWorker` | `bool` | 是否由工人播种（否则是玩家手动播种）。 |

#### `CropStageAdvanced`

```csharp
public readonly record struct CropStageAdvanced(long Tick, long Seq, EntityId Plot, int CropHandle, int Stage) : ISimEvent;
```

一株作物进入下一个生长阶段。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |
| `Stage` | `int` | 新的阶段下标。 |

#### `CropMatured`

```csharp
public readonly record struct CropMatured(long Tick, long Seq, EntityId Plot, int CropHandle) : ISimEvent;
```

一株作物成熟。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |

#### `CropWatered`

```csharp
public readonly record struct CropWatered(long Tick, long Seq, EntityId Plot, int CropHandle, long WateredUntilTick, WaterSource Source) : ISimEvent;
```

一株作物的浇水窗口被刷新。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |
| `WateredUntilTick` | `long` | 窗口终点 tick（不含）。 |
| `Source` | `WaterSource` | 浇水来源。 |

#### `CropDied`

```csharp
public readonly record struct CropDied(long Tick, long Seq, EntityId Plot, int CropHandle, CropDeathCause Cause) : ISimEvent;
```

一株作物死亡并从地块上移除。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |
| `Cause` | `CropDeathCause` | 死亡原因。 |

#### `CropHarvested`

```csharp
public readonly record struct CropHarvested(long Tick, long Seq, EntityId Plot, int CropHandle, int Units, int Quality, int PriceBonus, bool ByWorker, EntityId Vehicle) : ISimEvent;
```

一株作物被收获。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `CropHandle` | `int` | 作物句柄。 |
| `Units` | `int` | 收获单位数。 |
| `Quality` | `int` | 品质（0..4）。 |
| `PriceBonus` | `int` | 冻结进仓库的每单位加价（金额）。 |
| `ByWorker` | `bool` | 是否由工人收获（否则是玩家手动收获）。 |
| `Vehicle` | `EntityId` | 装货的车辆；[`EntityId.None`](api.md#entityid) 表示直接入仓。 |

#### `PestAppeared`

```csharp
public readonly record struct PestAppeared(long Tick, long Seq, EntityId Plot, int PestHandle) : ISimEvent;
```

地块出现虫害。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `PestHandle` | `int` | 害虫句柄。 |

#### `PestCleared`

```csharp
public readonly record struct PestCleared(long Tick, long Seq, EntityId Plot, int PestHandle) : ISimEvent;
```

地块虫害结束。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |
| `PestHandle` | `int` | 害虫句柄；-1 表示到期时没有匹配的害虫。 |

#### `PlotFallowed`

```csharp
public readonly record struct PlotFallowed(long Tick, long Seq, EntityId Plot) : ISimEvent;
```

地块进入撂荒。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |

#### `PlotTilled`

```csharp
public readonly record struct PlotTilled(long Tick, long Seq, EntityId Plot) : ISimEvent;
```

地块复耕。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 地块实体。 |

### 工人

#### `WorkerHired`

```csharp
public readonly record struct WorkerHired(long Tick, long Seq, EntityId Worker, int WorkerHandle) : ISimEvent;
```

雇了一名工人。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `WorkerHandle` | `int` | 工人模板句柄。 |

#### `WorkerFired`

```csharp
public readonly record struct WorkerFired(long Tick, long Seq, EntityId Worker, int WorkerHandle) : ISimEvent;
```

解雇了一名工人。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 已销毁的工人实体 id（销毁后 id 不复用）。 |
| `WorkerHandle` | `int` | 工人模板句柄。 |

#### `WorkerTaskStarted`

```csharp
public readonly record struct WorkerTaskStarted(long Tick, long Seq, EntityId Worker, EntityId Plot, WorkKind Task) : ISimEvent;
```

工人接到一项作业并开始干。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `Plot` | `EntityId` | 作业地块。 |
| `Task` | `WorkKind` | 作业类型。 |

#### `WorkerTaskCompleted`

```csharp
public readonly record struct WorkerTaskCompleted(long Tick, long Seq, EntityId Worker, EntityId Plot, WorkKind Task) : ISimEvent;
```

工人完成了一项作业。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `Plot` | `EntityId` | 作业地块。 |
| `Task` | `WorkKind` | 作业类型。 |

#### `WorkerAteLunch`

```csharp
public readonly record struct WorkerAteLunch(long Tick, long Seq, EntityId Worker, int LunchHandle, int StaminaGain, int PowerGain, int BrainGain, int SatisfactionGain) : ISimEvent;
```

工人吃了午饭。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `LunchHandle` | `int` | 菜单句柄；-1 表示没有可用的菜单。 |
| `StaminaGain` | `int` | 体力恢复量。 |
| `PowerGain` | `int` | 力量增加量。 |
| `BrainGain` | `int` | 脑力增加量。 |
| `SatisfactionGain` | `int` | 满意度增加量。 |

#### `WorkerEquipmentBought`

```csharp
public readonly record struct WorkerEquipmentBought(long Tick, long Seq, EntityId Worker, int EquipmentHandle) : ISimEvent;
```

工人买了装备。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `EquipmentHandle` | `int` | 装备句柄。 |

### 建筑、道路与土地

#### `BuildingPlaced`

```csharp
public readonly record struct BuildingPlaced(long Tick, long Seq, EntityId Building, int BuildingHandle, int X, int Y, long FinishTick) : ISimEvent;
```

放置了一座建筑（开工）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Building` | `EntityId` | 工地或建筑实体。 |
| `BuildingHandle` | `int` | 建筑句柄。 |
| `X` | `int` | 占地左上角列。 |
| `Y` | `int` | 占地左上角行。 |
| `FinishTick` | `long` | 完工 tick；立即建成的建筑等于 [`ISimEvent.Tick`](api.md#isimevent)。 |

#### `BuildingCompleted`

```csharp
public readonly record struct BuildingCompleted(long Tick, long Seq, EntityId Building, int BuildingHandle) : ISimEvent;
```

一座工地完工，开始提供效果。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Building` | `EntityId` | 建筑实体（与原工地是同一个实体）。 |
| `BuildingHandle` | `int` | 建筑句柄。 |

#### `BuildingDemolished`

```csharp
public readonly record struct BuildingDemolished(long Tick, long Seq, int BuildingHandle, int X, int Y, long GoldDelta) : ISimEvent;
```

一座建筑或工地被拆除。

| 字段 | 类型 | 说明 |
|---|---|---|
| `BuildingHandle` | `int` | 建筑句柄。 |
| `X` | `int` | 占地左上角列。 |
| `Y` | `int` | 占地左上角行。 |
| `GoldDelta` | `long` | 退款（正）或拆除费（负）。 |

#### `RoadPlaced`

```csharp
public readonly record struct RoadPlaced(long Tick, long Seq, int X, int Y) : ISimEvent;
```

铺了一段路。

| 字段 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 列。 |
| `Y` | `int` | 行。 |

#### `RoadRemoved`

```csharp
public readonly record struct RoadRemoved(long Tick, long Seq, int X, int Y, long GoldDelta) : ISimEvent;
```

拆了一段路。

| 字段 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 列。 |
| `Y` | `int` | 行。 |
| `GoldDelta` | `long` | 拆除费（负数）。 |

#### `LandPurchased`

```csharp
public readonly record struct LandPurchased(long Tick, long Seq, int LandHandle, EntityId Plot) : ISimEvent;
```

买下了一块待售土地。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LandHandle` | `int` | 土地句柄。 |
| `Plot` | `EntityId` | 新开垦的地块实体。 |

#### `ObstacleCleared`

```csharp
public readonly record struct ObstacleCleared(long Tick, long Seq, int LandHandle) : ISimEvent;
```

清理了一块土地上的山石。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LandHandle` | `int` | 土地句柄。 |

### 加工、道具、畜牧、采集与车辆

#### `FactoryJobStarted`

```csharp
public readonly record struct FactoryJobStarted(long Tick, long Seq, EntityId Job, int RecipeHandle, long EndTick) : ISimEvent;
```

加工厂开工。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Job` | `EntityId` | 作业实体。 |
| `RecipeHandle` | `int` | 加工配方句柄。 |
| `EndTick` | `long` | 完工 tick。 |

#### `FactoryJobCompleted`

```csharp
public readonly record struct FactoryJobCompleted(long Tick, long Seq, EntityId Job, int RecipeHandle, int CropHandle, int Units, int Quality) : ISimEvent;
```

加工成品入仓。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Job` | `EntityId` | 作业实体。 |
| `RecipeHandle` | `int` | 加工配方句柄。 |
| `CropHandle` | `int` | 成品作物句柄。 |
| `Units` | `int` | 成品单位数。 |
| `Quality` | `int` | 成品品质（0..4）。 |

#### `Combined`

```csharp
public readonly record struct Combined(long Tick, long Seq, int RecipeHandle, int CropHandle, int Units, int Quality) : ISimEvent;
```

完成一次组合配方。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RecipeHandle` | `int` | 组合配方句柄。 |
| `CropHandle` | `int` | 成品作物句柄。 |
| `Units` | `int` | 成品单位数。 |
| `Quality` | `int` | 成品品质（两组原料的较低者）。 |

#### `ItemBought`

```csharp
public readonly record struct ItemBought(long Tick, long Seq, int ItemHandle, int Units) : ISimEvent;
```

买了一件道具。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ItemHandle` | `int` | 道具句柄。 |
| `Units` | `int` | 买后的持有数。 |

#### `ItemUsed`

```csharp
public readonly record struct ItemUsed(long Tick, long Seq, int ItemHandle, EntityId Plot, int AffectedPlots) : ISimEvent;
```

使用了一件道具。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ItemHandle` | `int` | 道具句柄。 |
| `Plot` | `EntityId` | 目标地块；[`EntityId.None`](api.md#entityid) 表示全田生效。 |
| `AffectedPlots` | `int` | 受影响的地块数。 |

#### `AnimalBought`

```csharp
public readonly record struct AnimalBought(long Tick, long Seq, EntityId Animal, int AnimalHandle) : ISimEvent;
```

买了一头动物。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Animal` | `EntityId` | 动物实体。 |
| `AnimalHandle` | `int` | 动物句柄。 |

#### `AnimalsFed`

```csharp
public readonly record struct AnimalsFed(long Tick, long Seq, int AnimalHandle, int Animals, int FeedUnits) : ISimEvent;
```

给动物喂了食。

| 字段 | 类型 | 说明 |
|---|---|---|
| `AnimalHandle` | `int` | 动物句柄。 |
| `Animals` | `int` | 喂到的头数。 |
| `FeedUnits` | `int` | 消耗的饲料单位数。 |

#### `AnimalProduced`

```csharp
public readonly record struct AnimalProduced(long Tick, long Seq, int AnimalHandle, int CropHandle, int Units, int Quality) : ISimEvent;
```

动物产出并入仓。

| 字段 | 类型 | 说明 |
|---|---|---|
| `AnimalHandle` | `int` | 动物句柄。 |
| `CropHandle` | `int` | 产物作物句柄。 |
| `Units` | `int` | 产出单位数。 |
| `Quality` | `int` | 产物品质（0..4）。 |

#### `Gathered`

```csharp
public readonly record struct Gathered(long Tick, long Seq, int NodeHandle, int CropHandle, int Units, long Gold) : ISimEvent;
```

在采集点采了一次。

| 字段 | 类型 | 说明 |
|---|---|---|
| `NodeHandle` | `int` | 采集点句柄。 |
| `CropHandle` | `int` | 采到的作物句柄；-1 表示这次只拿到金币。 |
| `Units` | `int` | 采到的单位数。 |
| `Gold` | `long` | 采集金币。 |

#### `VehicleBought`

```csharp
public readonly record struct VehicleBought(long Tick, long Seq, EntityId Vehicle, int VehicleHandle) : ISimEvent;
```

买了一辆车。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Vehicle` | `EntityId` | 车辆实体。 |
| `VehicleHandle` | `int` | 车辆句柄。 |

#### `VehicleUpgraded`

```csharp
public readonly record struct VehicleUpgraded(long Tick, long Seq, EntityId Vehicle, int Level) : ISimEvent;
```

升级了一辆车。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Vehicle` | `EntityId` | 车辆实体。 |
| `Level` | `int` | 升级后的等级。 |

#### `VehicleLoaded`

```csharp
public readonly record struct VehicleLoaded(long Tick, long Seq, EntityId Vehicle, int CropHandle, int Units, int Quality, int PriceBonus) : ISimEvent;
```

收获的货物装上了车。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Vehicle` | `EntityId` | 车辆实体。 |
| `CropHandle` | `int` | 车载作物句柄。 |
| `Units` | `int` | 车载单位数。 |
| `Quality` | `int` | 车载货物品质。 |
| `PriceBonus` | `int` | 车载货物的冻结加价。 |

#### `VehicleUnloaded`

```csharp
public readonly record struct VehicleUnloaded(long Tick, long Seq, EntityId Vehicle, int CropHandle, int Units) : ISimEvent;
```

车把货物卸进了谷仓。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Vehicle` | `EntityId` | 车辆实体。 |
| `CropHandle` | `int` | 卸下的作物句柄。 |
| `Units` | `int` | 卸下的单位数。 |

#### `CropSold`

```csharp
public readonly record struct CropSold(long Tick, long Seq, int CropHandle, int Units, long Gold) : ISimEvent;
```

按标价直接卖出了作物。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CropHandle` | `int` | 作物句柄。 |
| `Units` | `int` | 卖出的单位数。 |
| `Gold` | `long` | 收入。 |

### 执照、研究、技能、图鉴、角色与观光

#### `LicensePurchased`

```csharp
public readonly record struct LicensePurchased(long Tick, long Seq, int LicenseHandle) : ISimEvent;
```

解锁了一张执照。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LicenseHandle` | `int` | 执照句柄。 |

#### `ResearchPurchased`

```csharp
public readonly record struct ResearchPurchased(long Tick, long Seq, int ResearchHandle) : ISimEvent;
```

完成了一项研究。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ResearchHandle` | `int` | 研究句柄。 |

#### `PlaceOpened`

```csharp
public readonly record struct PlaceOpened(long Tick, long Seq, int PlaceHandle) : ISimEvent;
```

开放了一处场所。

| 字段 | 类型 | 说明 |
|---|---|---|
| `PlaceHandle` | `int` | 场所句柄。 |

#### `InvestmentPurchased`

```csharp
public readonly record struct InvestmentPurchased(long Tick, long Seq, int InvestmentHandle, int Shares, long Cost) : ISimEvent;
```

入股了一家公司。

| 字段 | 类型 | 说明 |
|---|---|---|
| `InvestmentHandle` | `int` | 投资句柄。 |
| `Shares` | `int` | 入股后的累计份额。 |
| `Cost` | `long` | 本次入股金额（正数）。 |

#### `InvestmentDividendPaid`

```csharp
public readonly record struct InvestmentDividendPaid(long Tick, long Seq, int InvestmentHandle, int MonthIndex, long Gold) : ISimEvent;
```

收到一笔投资分红。

| 字段 | 类型 | 说明 |
|---|---|---|
| `InvestmentHandle` | `int` | 投资句柄。 |
| `MonthIndex` | `int` | 结算的月序号。 |
| `Gold` | `long` | 分红金额。 |

#### `BibleDiscovered`

```csharp
public readonly record struct BibleDiscovered(long Tick, long Seq, int BibleHandle, bool FirstTime, int Count) : ISimEvent;
```

登记了一次图鉴发现。

| 字段 | 类型 | 说明 |
|---|---|---|
| `BibleHandle` | `int` | 图鉴句柄。 |
| `FirstTime` | `bool` | 是否首次发现。 |
| `Count` | `int` | 累计次数。 |

#### `SkillGranted`

```csharp
public readonly record struct SkillGranted(long Tick, long Seq, int SkillHandle, bool Paid, long Price) : ISimEvent;
```

获得了一项技能。

| 字段 | 类型 | 说明 |
|---|---|---|
| `SkillHandle` | `int` | 技能句柄。 |
| `Paid` | `bool` | 是否付费购买（否则是系统授予）。 |
| `Price` | `long` | 购买价；系统授予时为 0。 |

#### `SkillShopRefreshed`

```csharp
public readonly record struct SkillShopRefreshed(long Tick, long Seq, bool Paid, long Cost, int Offers) : ISimEvent;
```

技能商店的货架刷新了。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Paid` | `bool` | 是否付费手动刷新（否则是新档首次上架或到期自动刷新）。 |
| `Cost` | `long` | 本次刷新扣的金币（自动刷新为 0）。 |
| `Offers` | `int` | 本次上架的技能数。 |

#### `CharacterDiscovered`

```csharp
public readonly record struct CharacterDiscovered(long Tick, long Seq, int CharacterHandle) : ISimEvent;
```

首次发现一名角色。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CharacterHandle` | `int` | 角色句柄。 |

#### `CharacterVisited`

```csharp
public readonly record struct CharacterVisited(long Tick, long Seq, int CharacterHandle, int SatisfactionGain, int Level) : ISimEvent;
```

一名角色到访。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CharacterHandle` | `int` | 角色句柄。 |
| `SatisfactionGain` | `int` | 本次增加的满足度进度。 |
| `Level` | `int` | 到访后的满足等级。 |

#### `TourDiscovered`

```csharp
public readonly record struct TourDiscovered(long Tick, long Seq, int TourHandle) : ISimEvent;
```

发现了一个观光点。

| 字段 | 类型 | 说明 |
|---|---|---|
| `TourHandle` | `int` | 观光点句柄。 |

#### `TourExecuted`

```csharp
public readonly record struct TourExecuted(long Tick, long Seq, int TourHandle, int Score, long Gold, int ResearchPoints, int ItemHandle, int ItemUnits) : ISimEvent;
```

执行了一次观光。

| 字段 | 类型 | 说明 |
|---|---|---|
| `TourHandle` | `int` | 观光点句柄。 |
| `Score` | `int` | 本次评分。 |
| `Gold` | `long` | 奖励金币（已扣执行费）。 |
| `ResearchPoints` | `int` | 奖励研究点（1 点折 1 金计入收入）。 |
| `ItemHandle` | `int` | 奖励道具句柄；-1 表示没有。 |
| `ItemUnits` | `int` | 奖励道具数量。 |

### 委托、评鉴、交货与剧情

#### `DeliveryOrderCreated`

```csharp
public readonly record struct DeliveryOrderCreated(long Tick, long Seq, int CustomerHandle, int CropHandle, int Units) : ISimEvent;
```

生成了一张顾客订单。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CustomerHandle` | `int` | 顾客句柄。 |
| `CropHandle` | `int` | 订单作物句柄。 |
| `Units` | `int` | 需求数量。 |

#### `DeliveryOrderExpired`

```csharp
public readonly record struct DeliveryOrderExpired(long Tick, long Seq, int CustomerHandle) : ISimEvent;
```

顾客订单过期。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CustomerHandle` | `int` | 顾客句柄。 |

#### `DeliveryOrderFulfilled`

```csharp
public readonly record struct DeliveryOrderFulfilled(long Tick, long Seq, int CustomerHandle, int CropHandle, int Units, long Gold) : ISimEvent;
```

顾客订单已交付。

| 字段 | 类型 | 说明 |
|---|---|---|
| `CustomerHandle` | `int` | 顾客句柄。 |
| `CropHandle` | `int` | 交付作物句柄。 |
| `Units` | `int` | 交付单位数。 |
| `Gold` | `long` | 收入。 |

#### `RequestAppeared`

```csharp
public readonly record struct RequestAppeared(long Tick, long Seq, int RequestHandle) : ISimEvent;
```

一条委托上架。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |

#### `RequestAccepted`

```csharp
public readonly record struct RequestAccepted(long Tick, long Seq, int RequestHandle, long DeadlineTick) : ISimEvent;
```

接下了一条委托。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |
| `DeadlineTick` | `long` | 截止 tick。 |

#### `RequestDelivered`

```csharp
public readonly record struct RequestDelivered(long Tick, long Seq, int RequestHandle, int CropHandle, int Units) : ISimEvent;
```

向委托交付了一批作物。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |
| `CropHandle` | `int` | 作物句柄。 |
| `Units` | `int` | 交付数量。 |

#### `RequestCompleted`

```csharp
public readonly record struct RequestCompleted(long Tick, long Seq, int RequestHandle, long RewardGold) : ISimEvent;
```

委托交齐并结算奖励。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |
| `RewardGold` | `long` | 奖励金币。 |

#### `RequestExpired`

```csharp
public readonly record struct RequestExpired(long Tick, long Seq, int RequestHandle) : ISimEvent;
```

委托过期。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RequestHandle` | `int` | 委托句柄。 |

#### `ContestOpened`

```csharp
public readonly record struct ContestOpened(long Tick, long Seq, int ContestHandle) : ISimEvent;
```

评鉴本月开放。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ContestHandle` | `int` | 评鉴句柄。 |

#### `ContestEntered`

```csharp
public readonly record struct ContestEntered(long Tick, long Seq, int ContestHandle, long Fee) : ISimEvent;
```

报名参加评鉴。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ContestHandle` | `int` | 评鉴句柄。 |
| `Fee` | `long` | 报名费（正数）。 |

#### `ContestJudged`

```csharp
public readonly record struct ContestJudged(long Tick, long Seq, int ContestHandle, int Score, int Quality, int Rank, long PrizeGold, int RivalCount, bool Won) : ISimEvent;
```

评鉴作品已评分。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ContestHandle` | `int` | 评鉴句柄。 |
| `Score` | `int` | 玩家得分。 |
| `Quality` | `int` | 参赛作物的平均品质。 |
| `Rank` | `int` | 名次（1 = 第一）。 |
| `PrizeGold` | `long` | 奖金。 |
| `RivalCount` | `int` | 电脑参赛者数。 |
| `Won` | `bool` | 是否夺冠。 |

#### `StoryAvailable`

```csharp
public readonly record struct StoryAvailable(long Tick, long Seq, int StoryHandle) : ISimEvent;
```

一条剧情到了出现月份。

| 字段 | 类型 | 说明 |
|---|---|---|
| `StoryHandle` | `int` | 剧情句柄。 |

#### `StoryChoiceMade`

```csharp
public readonly record struct StoryChoiceMade(long Tick, long Seq, int StoryHandle, int NodeIndex, int ChoiceIndex, RewardSummary Reward) : ISimEvent;
```

在剧情节点上做出了选择。

| 字段 | 类型 | 说明 |
|---|---|---|
| `StoryHandle` | `int` | 剧情句柄。 |
| `NodeIndex` | `int` | 选择所在的节点下标。 |
| `ChoiceIndex` | `int` | 选项下标。 |
| `Reward` | `RewardSummary` | 本次选择的奖励明细。 |

#### `StoryResolved`

```csharp
public readonly record struct StoryResolved(long Tick, long Seq, int StoryHandle) : ISimEvent;
```

剧情结束。

| 字段 | 类型 | 说明 |
|---|---|---|
| `StoryHandle` | `int` | 剧情句柄。 |

### 经济、排行、游客、日志与 mod

#### `MonthlyFinanceSettled`

```csharp
public readonly record struct MonthlyFinanceSettled(long Tick, long Seq, int MonthIndex, long Wages, long Upkeep, long Unpaid, long GoldBefore, long GoldAfter) : ISimEvent;
```

月末财务结算。

| 字段 | 类型 | 说明 |
|---|---|---|
| `MonthIndex` | `int` | 结算的月序号。 |
| `Wages` | `long` | 工资总额。 |
| `Upkeep` | `long` | 维护费总额。 |
| `Unpaid` | `long` | 因余额不足未扣的金额。 |
| `GoldBefore` | `long` | 结算前余额。 |
| `GoldAfter` | `long` | 结算后余额。 |

#### `TourismIncomePaid`

```csharp
public readonly record struct TourismIncomePaid(long Tick, long Seq, int MonthIndex, int Visitors, long Gold) : ISimEvent;
```

结算了一个月的观光门票。

| 字段 | 类型 | 说明 |
|---|---|---|
| `MonthIndex` | `int` | 结算的月序号。 |
| `Visitors` | `int` | 当月到访人次。 |
| `Gold` | `long` | 门票收入。 |

#### `MonthlyEventTriggered`

```csharp
public readonly record struct MonthlyEventTriggered(long Tick, long Seq, int EventHandle, RewardSummary Reward) : ISimEvent;
```

触发了一次月度事件。

| 字段 | 类型 | 说明 |
|---|---|---|
| `EventHandle` | `int` | 月度事件句柄。 |
| `Reward` | `RewardSummary` | 事件奖励明细。 |

#### `DelayedEventFired`

```csharp
public readonly record struct DelayedEventFired(long Tick, long Seq, int DelayHandle, RewardSummary Reward) : ISimEvent;
```

一条延迟事件到期。

| 字段 | 类型 | 说明 |
|---|---|---|
| `DelayHandle` | `int` | 延迟事件句柄。 |
| `Reward` | `RewardSummary` | 事件奖励明细。 |

#### `RankingCropSettled`

```csharp
public readonly record struct RankingCropSettled(long Tick, long Seq, int RankingHandle, int Rank, int BestRank, long BonusGold) : ISimEvent;
```

作物产量榜年度结算。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RankingHandle` | `int` | 榜单句柄。 |
| `Rank` | `int` | 本年名次（1..100；0 = 未上榜）。 |
| `BestRank` | `int` | 历史最佳名次。 |
| `BonusGold` | `long` | 本年发放的档位奖励。 |

#### `RankingFarmImproved`

```csharp
public readonly record struct RankingFarmImproved(long Tick, long Seq, int RankingHandle, int Rank, int BestRank, long BonusGold) : ISimEvent;
```

农场榜名次刷新。

| 字段 | 类型 | 说明 |
|---|---|---|
| `RankingHandle` | `int` | 榜单句柄。 |
| `Rank` | `int` | 当前名次（1..999）。 |
| `BestRank` | `int` | 历史最佳名次。 |
| `BonusGold` | `long` | 本次发放的里程碑奖励。 |

#### `FarmScoreSettled`

```csharp
public readonly record struct FarmScoreSettled(long Tick, long Seq, int YearIndex, long Score, int Rank, long BestScore, int TotalRanked) : ISimEvent;
```

农场价值分年度结算。

| 字段 | 类型 | 说明 |
|---|---|---|
| `YearIndex` | `int` | 结算的年序号。 |
| `Score` | `long` | 本年价值分。 |
| `Rank` | `int` | 本年名次（1 = 第一）。 |
| `BestScore` | `long` | 历史最佳价值分。 |
| `TotalRanked` | `int` | 参与排名的总数（玩家 + 对手）。 |

#### `VisitorArrived`

```csharp
public readonly record struct VisitorArrived(long Tick, long Seq, EntityId Visitor, int VisitorIndex, int Satisfaction) : ISimEvent;
```

一名游客入园。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Visitor` | `EntityId` | 游客实体。 |
| `VisitorIndex` | `int` | 当天的到访序号。 |
| `Satisfaction` | `int` | 入园满意度（0..100）。 |

#### `VisitorPurchased`

```csharp
public readonly record struct VisitorPurchased(long Tick, long Seq, EntityId Visitor, int CropHandle, int Units, long Gold) : ISimEvent;
```

一名游客买了东西。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Visitor` | `EntityId` | 游客实体。 |
| `CropHandle` | `int` | 买走的作物句柄。 |
| `Units` | `int` | 买走的单位数。 |
| `Gold` | `long` | 零售收入。 |

#### `VisitorDeparted`

```csharp
public readonly record struct VisitorDeparted(long Tick, long Seq, EntityId Visitor, long SpentGold) : ISimEvent;
```

一名游客离园。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Visitor` | `EntityId` | 已销毁的游客实体 id。 |
| `SpentGold` | `long` | 本次消费金额。 |

#### `EventLogAppended`

```csharp
public readonly record struct EventLogAppended(long Tick, long Seq, int LogHandle, long Value) : ISimEvent;
```

事件日志追加了一条记录。

| 字段 | 类型 | 说明 |
|---|---|---|
| `LogHandle` | `int` | 日志模板句柄。 |
| `Value` | `long` | 模板里的数值占位。 |

#### `ModGoldChanged`

```csharp
public readonly record struct ModGoldChanged(long Tick, long Seq, string SystemId, long GoldDelta) : ISimEvent;
```

mod 系统改了金币。

| 字段 | 类型 | 说明 |
|---|---|---|
| `SystemId` | `string` | mod 系统 id。 |
| `GoldDelta` | `long` | 金币变化。 |

#### `ModEntityDestroyed`

```csharp
public readonly record struct ModEntityDestroyed(long Tick, long Seq, string SystemId, EntityId Entity) : ISimEvent;
```

mod 系统销毁了一个实体。

| 字段 | 类型 | 说明 |
|---|---|---|
| `SystemId` | `string` | mod 系统 id。 |
| `Entity` | `EntityId` | 已销毁的实体 id。 |

#### `ModSystemDisabled`

```csharp
public readonly record struct ModSystemDisabled(long Tick, long Seq, string SystemId, string Reason) : ISimEvent;
```

一个 mod 系统因运行期故障被永久禁用。

| 字段 | 类型 | 说明 |
|---|---|---|
| `SystemId` | `string` | mod 系统 id。 |
| `Reason` | `string` | 诊断文本。 |

### 事件字段用到的枚举与结构

#### `CropDeathCause`

作物死亡原因。

| 成员 | 值 | 说明 |
|---|---|---|
| `Dry` | 0 | 连续干旱达到致死时长。 |
| `Flood` | 1 | 连续涝害达到致死时长。 |
| `Disaster` | 2 | 被周灾害清除。 |

#### `WaterSource`

浇水来源。

| 成员 | 值 | 说明 |
|---|---|---|
| `Manual` | 0 | 玩家手动浇水。 |
| `Auto` | 1 | 建筑或技能的自动浇水。 |

#### `RewardSummary`

```csharp
public readonly record struct RewardSummary(long GoldDelta, int GiftCropHandle, int GiftUnits, int WateredPlots);
```

一次奖励结算的明细（月度事件、延迟事件与剧情选项共用）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `GoldDelta` | `long` | 金币变化（正数为收入）。 |
| `GiftCropHandle` | `int` | 赠礼作物句柄；-1 表示没有赠礼。 |
| `GiftUnits` | `int` | 赠礼单位数。 |
| `WateredPlots` | `int` | 被补水的地块数。 |
