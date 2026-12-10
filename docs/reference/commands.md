# 命令参考

> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。
> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。
> 契约版本：1.0.0。
> 每条命令是一个 `sealed record`，实现 `ICommand`：内容引用用字符串 id，实体引用用 `EntityId`。
> 命令在调用时立即生效，不进 tick 队列；`ISimulation.Validate` 用同样的判定做预检但不改动世界。
> 「失败码」列列出该命令可能返回的 `CommandError`，各码的含义见 [api.md](api.md#commanderror)。

## 索引

**田地与作物**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`PlantCrop`](#plantcrop) | 在一块空地上手动播种。扣种子费；工人自动播种走 tick 内的工人系统，不经过这条命令。 | `NotAPlot`、`PlotFallowed`、`PlotOccupied`、`PlotClaimed`、`CropNotPlantable`、`SeasonNotAllowed`、`CropLocked`、`InsufficientGold`、`UnknownContent` |
| [`WaterPlot`](#waterplot) | 给地块上的作物浇水：把浇水窗口刷新为「现在 .. 现在 + 窗口时长」。 | `NotAPlot`、`NoCrop` |
| [`HarvestPlot`](#harvestplot) | 手动收获一株成熟作物，货物直接入仓（不经车辆）。 | `NotAPlot`、`NoCrop`、`CropNotMature`、`PlotClaimed` |
| [`TillPlot`](#tillplot) | 复耕一块撂荒的地块，扣开垦费。 | `NotAPlot`、`PlotNotFallowed`、`InsufficientGold` |
| [`FallowPlot`](#fallowplot) | 让一块地进入撂荒：撂荒期间不接活、不可播种。 | `NotAPlot`、`PlotFallowed`、`PlotOccupied`、`PlotClaimed` |
| [`SetPlotPlan`](#setplotplan) | 设置地块的种植计划：工人找活时按计划播种。 | `NotAPlot`、`UnknownContent` |
| [`SetPreferredWorker`](#setpreferredworker) | 指定负责某块地的工人；传 [`EntityId.None`](api.md#entityid) 表示不限定。 | `NotAPlot`、`NotAWorker` |

**工人**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`HireWorker`](#hireworker) | 按工人模板雇一名工人，出生在地图配置的工人出生点。 | `UnknownContent`、`HousingFull`、`InsufficientGold` |
| [`FireWorker`](#fireworker) | 解雇一名工人（机器人同样可解雇）。正在作业的工人立即离岗，占用的地块随之释放。 | `NotAWorker` |
| [`BuyEquipment`](#buyequipment) | 给工人买一件装备，装备的工量加成写入工人组件。 | `NotAWorker`、`UnknownContent`、`AlreadyEquipped`、`InsufficientGold` |

**建筑、道路与土地**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`PlaceBuilding`](#placebuilding) | 在指定格放置建筑：扣建造费并开工；有工期的建筑先成为工地，完工前不提供效果。 | `UnknownContent`、`BuildingLocked`、`OutOfBounds`、`CellReserved`、`CellOccupied`、`InsufficientGold` |
| [`PlaceBuildingAtNextFree`](#placebuildingatnextfree) | 自动找一块空地放置建筑：按行优先（先 y 后 x）扫描第一块能放下的位置。 | `UnknownContent`、`BuildingLocked`、`NoFreeCell`、`InsufficientGold` |
| [`DemolishBuilding`](#demolishbuilding) | 拆除某格上的建筑或工地。工地退还一半建造费；已建成的建筑扣拆除费。 | `NoBuildingAtCell` |
| [`PlaceRoad`](#placeroad) | 在指定草地格铺路，扣铺路费。 | `OutOfBounds`、`CellReserved`、`CellOccupied`、`NotGrass`、`InsufficientGold` |
| [`RemoveRoad`](#removeroad) | 拆掉指定格的道路，扣拆除费。 | `NotARoad` |
| [`PlaceRoadAny`](#placeroadany) | 按行优先（先 y 后 x）找第一块可铺路的草地铺路。 | `NoFreeCell`、`InsufficientGold` |
| [`RemoveRoadAny`](#removeroadany) | 按行优先（先 y 后 x）拆掉第一条道路。 | `NoRoad` |
| [`BuyLand`](#buyland) | 购买一块待售土地；购买后该地块槽位开垦为可耕地。 | `UnknownContent`、`AlreadyPurchased`、`PreviousPlotMissing`、`ObstacleInTheWay`、`CellOccupied`、`InsufficientGold` |
| [`ClearObstacle`](#clearobstacle) | 清理某块土地上的山石；被山石压住的地块槽位清理后才能开垦。 | `UnknownContent`、`NoObstacle`、`AlreadyCleared`、`InsufficientGold` |

**加工、道具、畜牧、采集与车辆**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`StartFactoryJob`](#startfactoryjob) | 开工一项加工配方：立即扣原料，到期后成品入仓。 | `UnknownContent`、`InvalidRecipe`、`RecipeLocked`、`BuildingRequired`、`MissingIngredient` |
| [`Combine`](#combine) | 执行一条组合配方：消耗两组原料与金币，产出成品（品质取两组原料的较低者）。 | `UnknownContent`、`InvalidRecipe`、`RecipeLocked`、`MissingIngredient`、`InsufficientGold` |
| [`BuyItem`](#buyitem) | 购买一件道具。 | `UnknownContent`、`ItemCapReached`、`InsufficientGold` |
| [`UseItem`](#useitem) | 使用一件道具，效果覆盖全田所有作物。 | `UnknownContent`、`ItemOutOfStock`、`NoCropInField` |
| [`UseItemAt`](#useitemat) | 对指定地块使用一件道具。 | `UnknownContent`、`ItemOutOfStock`、`NotAPlot`、`NoCropInField` |
| [`GrantItem`](#grantitem) | 直接发放道具（系统与调试入口；正常玩法通过购买、观光掉落与剧情赠礼获得）。 | `UnknownContent`、`InvalidArgument`、`ItemCapReached` |
| [`BuyAnimal`](#buyanimal) | 买一头动物。 | `UnknownContent`、`InsufficientGold` |
| [`FeedAnimals`](#feedanimals) | 给某种动物的全部存栏喂食（消耗仓库里的饲料作物）。 | `UnknownContent`、`NoAnimals`、`FeedNotConfigured`、`MissingFeed` |
| [`Gather`](#gather) | 在采集点采一次。 | `UnknownContent`、`NodeNotReady`、`SeasonClosed` |
| [`BuyVehicle`](#buyvehicle) | 买一辆车，停在地图配置的车库格。同一车型只能买一辆。 | `UnknownContent`、`AlreadyOwned`、`CellOccupied`、`InsufficientGold` |
| [`UpgradeVehicle`](#upgradevehicle) | 升级一辆车：载重提高一级。 | `NotAVehicle`、`MaxLevel`、`InsufficientGold` |
| [`SellCrop`](#sellcrop) | 按仓库标价直接卖出若干单位的作物。 | `UnknownContent`、`InvalidArgument`、`NotEnoughStock` |

**执照、研究、技能、图鉴与观光**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`PurchaseLicense`](#purchaselicense) | 购买一张执照，解锁它覆盖的作物、建筑或配方。 | `UnknownContent`、`AlreadyUnlocked`、`InsufficientGold` |
| [`PurchaseResearch`](#purchaseresearch) | 完成一项研究。 | `UnknownContent`、`AlreadyUnlocked`、`PrerequisiteNotMet`、`InsufficientGold` |
| [`OpenPlace`](#openplace) | 开放一处场所（满足开放条件后付费开放）。 | `UnknownContent`、`ConditionsNotMet`、`AlreadyOpened`、`InsufficientGold` |
| [`PurchaseInvestment`](#purchaseinvestment) | 入股一家公司；已入股且该公司允许追加入股时再次购买会增加份额并涨价。 | `UnknownContent`、`AlreadyInvested`、`InsufficientGold` |
| [`GrantSkill`](#grantskill) | 直接授予一项技能（系统与调试入口）。 | `UnknownContent`、`SkillAlreadyGranted` |
| [`BuySkill`](#buyskill) | 从技能商店的货架上买下一项技能并立即生效。 | `UnknownContent`、`SkillAlreadyGranted`、`SkillNotInShop`、`InsufficientGold` |
| [`RefreshSkillShop`](#refreshskillshop) | 付费立即重掷技能商店的货架，不等待自动刷新。 | `InsufficientGold` |
| [`DiscoverBibleEntry`](#discoverbibleentry) | 登记一次图鉴发现（系统与调试入口；正常玩法在收获、产出、赠礼时自动登记）。 | `UnknownContent`、`InvalidArgument` |
| [`DiscoverTours`](#discovertours) | 立即检查全部观光点的发现条件，把满足条件的标记为已发现。 | — |
| [`ExecuteTour`](#executetour) | 执行一次观光：按当前局面评分并发放奖励。 | `UnknownContent`、`TourNotFound`、`TourOnCooldown`、`InsufficientGold` |

**委托、评鉴、交货与剧情**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`AcceptRequest`](#acceptrequest) | 接下一条委托：期限从此刻起按委托的月数计算。 | `UnknownContent`、`RequestNotAvailable` |
| [`DeliverRequest`](#deliverrequest) | 向已接的委托交付指定数量的某种作物。 | `UnknownContent`、`RequestNotAccepted`、`CropNotRequested`、`NothingToDeliver`、`NotEnoughStock` |
| [`DeliverRequestAll`](#deliverrequestall) | 向已接的委托交付所有还差的数量（按需求逐项交齐）。 | `UnknownContent`、`RequestNotAccepted`、`NothingToDeliver` |
| [`FulfillDelivery`](#fulfilldelivery) | 交付当前的顾客订单。 | `NoActiveOrder`、`OrderAlreadyFulfilled`、`NotEnoughStock` |
| [`EnterContest`](#entercontest) | 报名参加本月开放的评鉴，扣报名费。 | `UnknownContent`、`ContestNotOpen`、`InsufficientGold` |
| [`SubmitContest`](#submitcontest) | 提交本月评鉴作品：从仓库取指定数量的参赛作物（高品质优先），评分并结算奖金与名次。 | `UnknownContent`、`NotEntered`、`AlreadyJudged`、`NotEnoughProduce` |
| [`ChooseStory`](#choosestory) | 在剧情的当前节点选择一个选项。 | `UnknownContent`、`StoryNotAvailable`、`StoryResolved`、`InvalidChoice` |

**系统与调试**

| 命令 | 作用 | 失败码 |
|---|---|---|
| [`SetSpeed`](#setspeed) | 设置模拟加速倍率。合法档位来自 `time.json` 的 `speed_multipliers`。 | `InvalidSpeed` |
| [`GrantGold`](#grantgold) | 直接增减金币（系统与调试入口）。 | `InvalidArgument` |
| [`ScheduleDelayedEvent`](#scheduledelayedevent) | 排期一条延迟事件。 | `UnknownContent` |
| [`AppendEventLog`](#appendeventlog) | 追加一条事件日志（系统与调试入口；正常玩法的日志由模拟层按 `event_log.json` 的触发器自动追加）。 | `UnknownContent` |

## 详情

### 田地与作物

#### `PlantCrop`

```csharp
public sealed record PlantCrop(EntityId Plot, string CropId) : ICommand;
```

在一块空地上手动播种。扣种子费；工人自动播种走 tick 内的工人系统，不经过这条命令。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -种子费，[`CommandResult.Entity`](api.md#commandresult) = 地块。
**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.PlotFallowed`](api.md#commanderror)、
[`CommandError.PlotOccupied`](api.md#commanderror)、[`CommandError.PlotClaimed`](api.md#commanderror)、
[`CommandError.CropNotPlantable`](api.md#commanderror)、[`CommandError.SeasonNotAllowed`](api.md#commanderror)、
[`CommandError.CropLocked`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)、
[`CommandError.UnknownContent`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块（带 [`Soil`](state.md#soil) 的实体）。 |
| `CropId` | `string` | 作物 id。 |

#### `WaterPlot`

```csharp
public sealed record WaterPlot(EntityId Plot) : ICommand;
```

给地块上的作物浇水：把浇水窗口刷新为「现在 .. 现在 + 窗口时长」。

**成功**：[`CommandResult.Entity`](api.md#commandresult) = 地块。窗口时长 = `water_window_ticks` ×（1 + 技能加成）。
**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.NoCrop`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |

#### `HarvestPlot`

```csharp
public sealed record HarvestPlot(EntityId Plot) : ICommand;
```

手动收获一株成熟作物，货物直接入仓（不经车辆）。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 收获单位数，[`CommandResult.Entity`](api.md#commandresult) = 地块。
产量、品质与冻结加价按 [`ICropRules`](api.md#icroprules) 的预估公式结算，与工人收获同一套公式。
连作作物收获后回到第 0 阶段；达到 `max_harvests` 的作物收获后移除。
**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.NoCrop`](api.md#commanderror)、
[`CommandError.CropNotMature`](api.md#commanderror)、[`CommandError.PlotClaimed`](api.md#commanderror)（工人正在这块地上作业）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |

#### `TillPlot`

```csharp
public sealed record TillPlot(EntityId Plot) : ICommand;
```

复耕一块撂荒的地块，扣开垦费。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -开垦费。
**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.PlotNotFallowed`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |

#### `FallowPlot`

```csharp
public sealed record FallowPlot(EntityId Plot) : ICommand;
```

让一块地进入撂荒：撂荒期间不接活、不可播种。

**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.PlotFallowed`](api.md#commanderror)、
[`CommandError.PlotOccupied`](api.md#commanderror)（地里有作物）、[`CommandError.PlotClaimed`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |

#### `SetPlotPlan`

```csharp
public sealed record SetPlotPlan(EntityId Plot, string CropId, bool Enabled) : ICommand;
```

设置地块的种植计划：工人找活时按计划播种。

**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.UnknownContent`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |
| `CropId` | `string` | 计划播种的作物 id；`Enabled` 为 false 时可忽略。 |
| `Enabled` | `bool` | 是否启用计划。 |

#### `SetPreferredWorker`

```csharp
public sealed record SetPreferredWorker(EntityId Plot, EntityId Worker) : ICommand;
```

指定负责某块地的工人；传 [`EntityId.None`](api.md#entityid) 表示不限定。

**失败**：[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.NotAWorker`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Plot` | `EntityId` | 目标地块。 |
| `Worker` | `EntityId` | 工人实体，或 [`EntityId.None`](api.md#entityid)。 |

### 工人

#### `HireWorker`

```csharp
public sealed record HireWorker(string WorkerId) : ICommand;
```

按工人模板雇一名工人，出生在地图配置的工人出生点。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -雇佣费，[`CommandResult.Entity`](api.md#commandresult) = 新工人。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.HousingFull`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `WorkerId` | `string` | 工人模板 id。 |

#### `FireWorker`

```csharp
public sealed record FireWorker(EntityId Worker) : ICommand;
```

解雇一名工人（机器人同样可解雇）。正在作业的工人立即离岗，占用的地块随之释放。

**失败**：[`CommandError.NotAWorker`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |

#### `BuyEquipment`

```csharp
public sealed record BuyEquipment(EntityId Worker, string EquipmentId) : ICommand;
```

给工人买一件装备，装备的工量加成写入工人组件。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -装备费。
**失败**：[`CommandError.NotAWorker`](api.md#commanderror)、[`CommandError.UnknownContent`](api.md#commanderror)、
[`CommandError.AlreadyEquipped`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Worker` | `EntityId` | 工人实体。 |
| `EquipmentId` | `string` | 装备 id。 |

### 建筑、道路与土地

#### `PlaceBuilding`

```csharp
public sealed record PlaceBuilding(string BuildingId, int X, int Y) : ICommand;
```

在指定格放置建筑：扣建造费并开工；有工期的建筑先成为工地，完工前不提供效果。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -建造费，[`CommandResult.Entity`](api.md#commandresult) = 工地或建筑实体。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.BuildingLocked`](api.md#commanderror)、
[`CommandError.OutOfBounds`](api.md#commanderror)、[`CommandError.CellReserved`](api.md#commanderror)、
[`CommandError.CellOccupied`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `BuildingId` | `string` | 建筑 id。 |
| `X` | `int` | 占地左上角列。 |
| `Y` | `int` | 占地左上角行。 |

#### `PlaceBuildingAtNextFree`

```csharp
public sealed record PlaceBuildingAtNextFree(string BuildingId) : ICommand;
```

自动找一块空地放置建筑：按行优先（先 y 后 x）扫描第一块能放下的位置。

**成功**：结果同 [`PlaceBuilding`](commands.md#placebuilding)，位置读新实体的 [`GridPosition`](state.md#gridposition)。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.BuildingLocked`](api.md#commanderror)、
[`CommandError.NoFreeCell`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `BuildingId` | `string` | 建筑 id。 |

#### `DemolishBuilding`

```csharp
public sealed record DemolishBuilding(int X, int Y) : ICommand;
```

拆除某格上的建筑或工地。工地退还一半建造费；已建成的建筑扣拆除费。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 退款（正）或拆除费（负）。
**失败**：[`CommandError.NoBuildingAtCell`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 占地内任意一格的列。 |
| `Y` | `int` | 占地内任意一格的行。 |

#### `PlaceRoad`

```csharp
public sealed record PlaceRoad(int X, int Y) : ICommand;
```

在指定草地格铺路，扣铺路费。

**失败**：[`CommandError.OutOfBounds`](api.md#commanderror)、[`CommandError.CellReserved`](api.md#commanderror)、
[`CommandError.CellOccupied`](api.md#commanderror)、[`CommandError.NotGrass`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 列。 |
| `Y` | `int` | 行。 |

#### `RemoveRoad`

```csharp
public sealed record RemoveRoad(int X, int Y) : ICommand;
```

拆掉指定格的道路，扣拆除费。

**失败**：[`CommandError.NotARoad`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `X` | `int` | 列。 |
| `Y` | `int` | 行。 |

#### `PlaceRoadAny`

```csharp
public sealed record PlaceRoadAny : ICommand
```

按行优先（先 y 后 x）找第一块可铺路的草地铺路。

**失败**：[`CommandError.NoFreeCell`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 成员 | 说明 |
|---|---|
| `PlaceRoadAny()` | 按行优先（先 y 后 x）找第一块可铺路的草地铺路。 |

#### `RemoveRoadAny`

```csharp
public sealed record RemoveRoadAny : ICommand
```

按行优先（先 y 后 x）拆掉第一条道路。

**失败**：[`CommandError.NoRoad`](api.md#commanderror)。

| 成员 | 说明 |
|---|---|
| `RemoveRoadAny()` | 按行优先（先 y 后 x）拆掉第一条道路。 |

#### `BuyLand`

```csharp
public sealed record BuyLand(string LandId) : ICommand;
```

购买一块待售土地；购买后该地块槽位开垦为可耕地。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -地价，[`CommandResult.Entity`](api.md#commandresult) = 新地块。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.AlreadyPurchased`](api.md#commanderror)、
[`CommandError.PreviousPlotMissing`](api.md#commanderror)、[`CommandError.ObstacleInTheWay`](api.md#commanderror)、
[`CommandError.CellOccupied`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `LandId` | `string` | 待售土地 id。 |

#### `ClearObstacle`

```csharp
public sealed record ClearObstacle(string LandId) : ICommand;
```

清理某块土地上的山石；被山石压住的地块槽位清理后才能开垦。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -清理费。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.NoObstacle`](api.md#commanderror)、
[`CommandError.AlreadyCleared`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `LandId` | `string` | 待售土地 id。 |

### 加工、道具、畜牧、采集与车辆

#### `StartFactoryJob`

```csharp
public sealed record StartFactoryJob(string RecipeId) : ICommand;
```

开工一项加工配方：立即扣原料，到期后成品入仓。

**成功**：[`CommandResult.Entity`](api.md#commandresult) = 新作业，[`CommandResult.Amount`](api.md#commandresult) = 成品单位数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InvalidRecipe`](api.md#commanderror)、
[`CommandError.RecipeLocked`](api.md#commanderror)、[`CommandError.BuildingRequired`](api.md#commanderror)、
[`CommandError.MissingIngredient`](api.md#commanderror)（[`CommandResult.Subject`](api.md#commandresult) = 缺的作物句柄，
[`CommandResult.Required`](api.md#commandresult) = 缺口）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `RecipeId` | `string` | 加工配方 id。 |

#### `Combine`

```csharp
public sealed record Combine(string RecipeId) : ICommand;
```

执行一条组合配方：消耗两组原料与金币，产出成品（品质取两组原料的较低者）。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -配方金币，[`CommandResult.Amount`](api.md#commandresult) = 成品单位数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InvalidRecipe`](api.md#commanderror)、
[`CommandError.RecipeLocked`](api.md#commanderror)、[`CommandError.MissingIngredient`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `RecipeId` | `string` | 组合配方 id。 |

#### `BuyItem`

```csharp
public sealed record BuyItem(string ItemId) : ICommand;
```

购买一件道具。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -价格，[`CommandResult.Amount`](api.md#commandresult) = 买后的持有数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.ItemCapReached`](api.md#commanderror)
（[`CommandResult.Required`](api.md#commandresult) = 上限）、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ItemId` | `string` | 道具 id。 |

#### `UseItem`

```csharp
public sealed record UseItem(string ItemId) : ICommand;
```

使用一件道具，效果覆盖全田所有作物。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 受影响的地块数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.ItemOutOfStock`](api.md#commanderror)、
[`CommandError.NoCropInField`](api.md#commanderror)（不消耗道具）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ItemId` | `string` | 道具 id。 |

#### `UseItemAt`

```csharp
public sealed record UseItemAt(string ItemId, EntityId Plot) : ICommand;
```

对指定地块使用一件道具。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 1。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.ItemOutOfStock`](api.md#commanderror)、
[`CommandError.NotAPlot`](api.md#commanderror)、[`CommandError.NoCropInField`](api.md#commanderror)（不消耗道具）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ItemId` | `string` | 道具 id。 |
| `Plot` | `EntityId` | 目标地块。 |

#### `GrantItem`

```csharp
public sealed record GrantItem(string ItemId, int Units) : ICommand;
```

直接发放道具（系统与调试入口；正常玩法通过购买、观光掉落与剧情赠礼获得）。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 发放后的持有数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InvalidArgument`](api.md#commanderror)、
[`CommandError.ItemCapReached`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ItemId` | `string` | 道具 id。 |
| `Units` | `int` | 发放数量（正数）。 |

#### `BuyAnimal`

```csharp
public sealed record BuyAnimal(string AnimalId) : ICommand;
```

买一头动物。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -买入价，[`CommandResult.Entity`](api.md#commandresult) = 新动物。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `AnimalId` | `string` | 动物 id。 |

#### `FeedAnimals`

```csharp
public sealed record FeedAnimals(string AnimalId) : ICommand;
```

给某种动物的全部存栏喂食（消耗仓库里的饲料作物）。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 喂到的头数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.NoAnimals`](api.md#commanderror)、
[`CommandError.FeedNotConfigured`](api.md#commanderror)、[`CommandError.MissingFeed`](api.md#commanderror)
（[`CommandResult.Subject`](api.md#commandresult) = 饲料作物句柄，[`CommandResult.Required`](api.md#commandresult) = 缺口）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `AnimalId` | `string` | 动物 id。 |

#### `Gather`

```csharp
public sealed record Gather(string NodeId) : ICommand;
```

在采集点采一次。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 采到的单位数（没有作物产出时为 0），
[`CommandResult.GoldDelta`](api.md#commandresult) = 采集金币。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.NodeNotReady`](api.md#commanderror)、
[`CommandError.SeasonClosed`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `NodeId` | `string` | 采集点 id。 |

#### `BuyVehicle`

```csharp
public sealed record BuyVehicle(string VehicleId) : ICommand;
```

买一辆车，停在地图配置的车库格。同一车型只能买一辆。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -购车费，[`CommandResult.Entity`](api.md#commandresult) = 新车辆。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.AlreadyOwned`](api.md#commanderror)、
[`CommandError.CellOccupied`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `VehicleId` | `string` | 车辆 id。 |

#### `UpgradeVehicle`

```csharp
public sealed record UpgradeVehicle(EntityId Vehicle) : ICommand;
```

升级一辆车：载重提高一级。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -升级费，[`CommandResult.Amount`](api.md#commandresult) = 升级后的等级。
**失败**：[`CommandError.NotAVehicle`](api.md#commanderror)、[`CommandError.MaxLevel`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Vehicle` | `EntityId` | 车辆实体。 |

#### `SellCrop`

```csharp
public sealed record SellCrop(string CropId, int Units, int Quality = -1) : ICommand;
```

按仓库标价直接卖出若干单位的作物。

扣货顺序：品质升序、冻结加价升序、实体 id 升序。单价按
[`IPriceRules.UnitPrice`](api.md#ipricerules)（与交货、游客零售同一条单价链）。
**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 收入，[`CommandResult.Amount`](api.md#commandresult) = 卖出的单位数。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InvalidArgument`](api.md#commanderror)、
[`CommandError.NotEnoughStock`](api.md#commanderror)（[`CommandResult.Required`](api.md#commandresult) = 缺口）。

| 参数 | 类型 | 说明 |
|---|---|---|
| `CropId` | `string` | 作物 id。 |
| `Units` | `int` | 卖出单位数（正数）。 |
| `Quality` | `int` | 只卖指定品质（0..4）；-1 表示不限品质。 |

### 执照、研究、技能、图鉴与观光

#### `PurchaseLicense`

```csharp
public sealed record PurchaseLicense(string LicenseId) : ICommand;
```

购买一张执照，解锁它覆盖的作物、建筑或配方。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.AlreadyUnlocked`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `LicenseId` | `string` | 执照 id。 |

#### `PurchaseResearch`

```csharp
public sealed record PurchaseResearch(string ResearchId) : ICommand;
```

完成一项研究。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.AlreadyUnlocked`](api.md#commanderror)、
[`CommandError.PrerequisiteNotMet`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ResearchId` | `string` | 研究 id。 |

#### `OpenPlace`

```csharp
public sealed record OpenPlace(string PlaceId) : ICommand;
```

开放一处场所（满足开放条件后付费开放）。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.ConditionsNotMet`](api.md#commanderror)、
[`CommandError.AlreadyOpened`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `PlaceId` | `string` | 场所 id。 |

#### `PurchaseInvestment`

```csharp
public sealed record PurchaseInvestment(string InvestmentId) : ICommand;
```

入股一家公司；已入股且该公司允许追加入股时再次购买会增加份额并涨价。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -本次入股金额，[`CommandResult.Amount`](api.md#commandresult) = 累计份额。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.AlreadyInvested`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `InvestmentId` | `string` | 投资 id。 |

#### `GrantSkill`

```csharp
public sealed record GrantSkill(string SkillId) : ICommand;
```

直接授予一项技能（系统与调试入口）。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.SkillAlreadyGranted`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `SkillId` | `string` | 技能 id。 |

#### `BuySkill`

```csharp
public sealed record BuySkill(string SkillId) : ICommand;
```

从技能商店的货架上买下一项技能并立即生效。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -售价，[`CommandResult.Entity`](api.md#commandresult) = 售出的货架槽位实体，
[`CommandResult.Amount`](api.md#commandresult) = 槽位下标。槽位售出后保持「已售」直到下一次刷新。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.SkillAlreadyGranted`](api.md#commanderror)、
[`CommandError.SkillNotInShop`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `SkillId` | `string` | 技能 id。 |

#### `RefreshSkillShop`

```csharp
public sealed record RefreshSkillShop : ICommand
```

付费立即重掷技能商店的货架，不等待自动刷新。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = -刷新费，[`CommandResult.Amount`](api.md#commandresult) = 本次上架的技能数。
**失败**：[`CommandError.InsufficientGold`](api.md#commanderror)。

| 成员 | 说明 |
|---|---|
| `RefreshSkillShop()` | 付费立即重掷技能商店的货架，不等待自动刷新。 |

#### `DiscoverBibleEntry`

```csharp
public sealed record DiscoverBibleEntry(string BibleId, int Count = 1) : ICommand;
```

登记一次图鉴发现（系统与调试入口；正常玩法在收获、产出、赠礼时自动登记）。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.InvalidArgument`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `BibleId` | `string` | 图鉴条目 id。 |
| `Count` | `int` | 累计次数增量（正数）。 |

#### `DiscoverTours`

```csharp
public sealed record DiscoverTours : ICommand
```

立即检查全部观光点的发现条件，把满足条件的标记为已发现。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 本次新发现的观光点数。

| 成员 | 说明 |
|---|---|
| `DiscoverTours()` | 立即检查全部观光点的发现条件，把满足条件的标记为已发现。 |

#### `ExecuteTour`

```csharp
public sealed record ExecuteTour(string TourId) : ICommand;
```

执行一次观光：按当前局面评分并发放奖励。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 奖励金币减去执行费的净额，
[`CommandResult.Amount`](api.md#commandresult) = 本次评分。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.TourNotFound`](api.md#commanderror)、
[`CommandError.TourOnCooldown`](api.md#commanderror)、[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `TourId` | `string` | 观光点 id。 |

### 委托、评鉴、交货与剧情

#### `AcceptRequest`

```csharp
public sealed record AcceptRequest(string RequestId) : ICommand;
```

接下一条委托：期限从此刻起按委托的月数计算。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.RequestNotAvailable`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `RequestId` | `string` | 委托 id。 |

#### `DeliverRequest`

```csharp
public sealed record DeliverRequest(string RequestId, string CropId, int Units) : ICommand;
```

向已接的委托交付指定数量的某种作物。

扣货顺序：品质升序、冻结加价升序、实体 id 升序。交齐全部需求时结算奖励。
**成功**：[`CommandResult.Amount`](api.md#commandresult) = 实际交付数；交齐时 [`CommandResult.GoldDelta`](api.md#commandresult) = 奖励。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.RequestNotAccepted`](api.md#commanderror)、
[`CommandError.CropNotRequested`](api.md#commanderror)、[`CommandError.NothingToDeliver`](api.md#commanderror)、
[`CommandError.NotEnoughStock`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `RequestId` | `string` | 委托 id。 |
| `CropId` | `string` | 作物 id。 |
| `Units` | `int` | 交付数量（正数）。 |

#### `DeliverRequestAll`

```csharp
public sealed record DeliverRequestAll(string RequestId) : ICommand;
```

向已接的委托交付所有还差的数量（按需求逐项交齐）。

**成功**：[`CommandResult.Amount`](api.md#commandresult) = 实际交付总数；交齐时 [`CommandResult.GoldDelta`](api.md#commandresult) = 奖励。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.RequestNotAccepted`](api.md#commanderror)、
[`CommandError.NothingToDeliver`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `RequestId` | `string` | 委托 id。 |

#### `FulfillDelivery`

```csharp
public sealed record FulfillDelivery : ICommand
```

交付当前的顾客订单。

先按顾客单价链算清总金额，再一次性扣货，没有中间态。
**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 收入，[`CommandResult.Amount`](api.md#commandresult) = 交付单位数。
**失败**：[`CommandError.NoActiveOrder`](api.md#commanderror)、[`CommandError.OrderAlreadyFulfilled`](api.md#commanderror)、
[`CommandError.NotEnoughStock`](api.md#commanderror)（[`CommandResult.Required`](api.md#commandresult) = 缺口）。

| 成员 | 说明 |
|---|---|
| `FulfillDelivery()` | 交付当前的顾客订单。 |

#### `EnterContest`

```csharp
public sealed record EnterContest(string ContestId) : ICommand;
```

报名参加本月开放的评鉴，扣报名费。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.ContestNotOpen`](api.md#commanderror)、
[`CommandError.InsufficientGold`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ContestId` | `string` | 评鉴 id。 |

#### `SubmitContest`

```csharp
public sealed record SubmitContest(string ContestId) : ICommand;
```

提交本月评鉴作品：从仓库取指定数量的参赛作物（高品质优先），评分并结算奖金与名次。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 奖金，[`CommandResult.Amount`](api.md#commandresult) = 名次（1 = 第一）。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.NotEntered`](api.md#commanderror)、
[`CommandError.AlreadyJudged`](api.md#commanderror)、[`CommandError.NotEnoughProduce`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `ContestId` | `string` | 评鉴 id。 |

#### `ChooseStory`

```csharp
public sealed record ChooseStory(string StoryId, int ChoiceIndex) : ICommand;
```

在剧情的当前节点选择一个选项。

**成功**：[`CommandResult.GoldDelta`](api.md#commandresult) = 剧情金币变化（余额不足时截断到 0），
[`CommandResult.Amount`](api.md#commandresult) = 1 表示剧情已结束，0 表示还有后续节点。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)、[`CommandError.StoryNotAvailable`](api.md#commanderror)、
[`CommandError.StoryResolved`](api.md#commanderror)、[`CommandError.InvalidChoice`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `StoryId` | `string` | 剧情 id。 |
| `ChoiceIndex` | `int` | 当前节点的选项下标（从 0 起）。 |

### 系统与调试

#### `SetSpeed`

```csharp
public sealed record SetSpeed(int Speed) : ICommand;
```

设置模拟加速倍率。合法档位来自 `time.json` 的 `speed_multipliers`。

**失败**：[`CommandError.InvalidSpeed`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Speed` | `int` | 加速倍率。 |

#### `GrantGold`

```csharp
public sealed record GrantGold(long Amount) : ICommand;
```

直接增减金币（系统与调试入口）。

**失败**：[`CommandError.InvalidArgument`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `Amount` | `long` | 金额；正数为收入，负数为支出，0 无效。 |

#### `ScheduleDelayedEvent`

```csharp
public sealed record ScheduleDelayedEvent(string DelayedEventId, long DelayTicks = -1) : ICommand;
```

排期一条延迟事件。

**成功**：[`CommandResult.Entity`](api.md#commandresult) = 排期记录实体。
**失败**：[`CommandError.UnknownContent`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `DelayedEventId` | `string` | 延迟事件 id。 |
| `DelayTicks` | `long` | 延迟 tick 数；负数表示用定义里的 `wait_ticks`，0 表示下一个 tick 触发。 |

#### `AppendEventLog`

```csharp
public sealed record AppendEventLog(string LogId, long Value = 0) : ICommand;
```

追加一条事件日志（系统与调试入口；正常玩法的日志由模拟层按 `event_log.json` 的触发器自动追加）。

**失败**：[`CommandError.UnknownContent`](api.md#commanderror)。

| 参数 | 类型 | 说明 |
|---|---|---|
| `LogId` | `string` | 事件日志模板 id。 |
| `Value` | `long` | 模板里数值占位符的值。 |
