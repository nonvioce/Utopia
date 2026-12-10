# 宿主 API 参考

> 本文件由 `tools/DocGen` 根据 `src/Funfun.Sim.Abstractions` 的源码与 XML 注释自动生成，请勿手改。
> 重新生成：`dotnet run --project tools/DocGen`；校验是否过期：`dotnet run --project tools/DocGen -- --check`。
> 契约版本：1.0.0。
> 这里是不带数据的契约类型：门面、结果、错误码、异常、世界视图、日历、规则查询与内容入口。
> 命令见 [commands.md](commands.md)，事件见 [events.md](events.md)，状态组件见 [state.md](state.md)，内容表见 [content.md](content.md)。

## 目录

| 分组 | 类型 |
|---|---|
| 入口与门面 | `ISimulation`、`ISimulationFactory`、`NewGameOptions`、`SimulationLoadResult`、`TickAdvanceResult`、`Snapshot`、`SimApiVersion`、`ModSystemFailure` |
| 命令、事件与系统顺序 | `ICommand`、`ISimEvent`、`CommandResult`、`CommandError`、`SystemIds` |
| 异常与读档错误 | `SimException`、`WorldException`、`ContentException`、`SaveException`、`SaveError` |
| 世界、组件与实体 | `IWorldView`、`DynamicRow`、`IComponent`、`IKeyedComponent`、`IPairKeyedComponent`、`EntityId` |
| 时间与空间 | `ICalendar`、`GameDate`、`GridPoint` |
| 规则查询 | `IRules`、`RuleUnits`、`IPriceRules`、`ICropRules`、`IGrowthRules`、`IFieldRules`、`IWorkerRules`、`IUnlockRules`、`ISkillRules`、`IInventoryRules`、`IEconomyRules`、`IRankingRules`、`ITourRules`、`IContestRules`、`IProductionRules`、`IMapRules`、`SkillModifiers` |
| 内容加载 | `IContent`、`IContentTable<T>`、`ContentLoadOptions`、`ContentLoadResult`、`ContentIssue`、`ContentFingerprint` |

## 入口与门面

### `ISimulation`

```csharp
public interface ISimulation
```

模拟层门面：上层只通过它读写游戏。上层负责渲染，模拟层保证游戏完整。

时间：模拟层自己持有 tick 主循环。宿主每个渲染帧调用 [`ISimulation.Update`](api.md#isimulation)，
传入真实时间（Unix 毫秒）；模拟层把它换算成 tick 数并推进。真实时间从不写进游戏状态。

命令：[`ISimulation.Execute`](api.md#isimulation) 立即生效并返回结果；预期内的失败用错误码表达，不抛异常。
[`ISimulation.Validate`](api.md#isimulation) 做同样的检查但不改动世界，供界面预检（按钮可用性）。

事件：[`ISimulation.DrainEvents`](api.md#isimulation) 取走自上次调用以来产生的事件，顺序确定。

线程：同一个实例不可并发调用；全部方法都在调用方线程上同步执行。

| 成员 | 说明 |
|---|---|
| `SimApiVersion ApiVersion { get; }` | 本实例实现的契约版本。 |
| `IWorldView World { get; }` | 只读世界视图：组件查询与 mod 动态组件查询。 |
| `IContent Content { get; }` | 本局使用的全部内容表（已合并 mod 与补丁）。 |
| `ICalendar Calendar { get; }` | 本局使用的日历。 |
| `IRules Rules { get; }` | 只读规则查询：售价、产量、生长、解锁、排名等派生值。 |
| `long Tick { get; }` | 当前绝对 tick（从新档 0 开始，只统计在线模拟的 tick）。 |
| `GameDate Date { get; }` | 当前 tick 解析出的游戏日历。 |
| `int Speed { get; }` | 当前加速倍率（1 表示不加速）。 |
| `bool IsPaused { get; }` | 是否处于暂停。暂停不是游戏状态，不进存档。 |
| `IReadOnlyList<ModSystemFailure> ModSystemFailures { get; }` | 运行期被禁用的 mod 系统及原因（按发生顺序）。 |
| `void SetPaused(bool paused)` | 暂停或恢复。暂停期间 [`ISimulation.Update`](api.md#isimulation) 只把真实时间锚点前移，不推进 tick、不触发挂机结算； 暂停前未消化的时间作废。 |
| `TickAdvanceResult Update(long realNowUnixMs)` | 按真实时间推进。返回本次实际推进的 tick 数与挂机结算结果。<br>参数 `realNowUnixMs`：宿主当前真实时间（Unix 毫秒，UTC）。 |
| `void Step(int ticks = 1)` | 同步推进指定个数的 tick（测试、回放与宿主主动快进使用）；不经过真实时间换算。<br>异常 `ArgumentOutOfRangeException`：ticks 为负。 |
| `CommandResult Execute(ICommand command)` | 执行命令。预期内的失败返回 [`CommandResult.IsSuccess`](api.md#commandresult) = false。<br>异常 `ArgumentNullException`：command 为 null。 |
| `CommandResult Validate(ICommand command)` | 预检命令：与 [`ISimulation.Execute`](api.md#isimulation) 同样的判定，但不改动世界、不产生事件。<br>异常 `ArgumentNullException`：command 为 null。 |
| `IReadOnlyList<ISimEvent> DrainEvents()` | 取走自上次调用以来产生的全部事件（按发生顺序）；调用后队列为空。 |
| `string Save()` | 把完整游戏状态编码成存档文本（不含文件 IO）。 |
| `Snapshot CaptureSnapshot()` | 生成覆盖全部组件的规范快照与指纹（确定性校验与回放使用）。 |

### `ISimulationFactory`

```csharp
public interface ISimulationFactory
```

模拟层入口：加载内容、创建新档、读档。实现由 `Funfun.Sim` 程序集提供。

契约工程只声明接口；上层这样接入：

```text

ISimulationFactory factory = new Funfun.Sim.SimulationFactory();
ContentLoadResult content = factory.LoadContent(new ContentLoadOptions(dataRoot, modsRoot));
ISimulation sim = factory.CreateNew(content.Content!, new NewGameOptions(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
```

| 成员 | 说明 |
|---|---|
| `SimApiVersion ApiVersion { get; }` | 契约版本。 |
| `ContentLoadResult LoadContent(ContentLoadOptions options)` | 从目录加载基础内容与 mod，校验并合并。基础内容无效时 [`ContentLoadResult.IsSuccess`](api.md#contentloadresult) 为 false。<br>异常 `ArgumentNullException`：options 为 null。 |
| `ISimulation CreateNew(IContent content, NewGameOptions options)` | 按内容表创建新档。初始地块、钱包、初始道具、图鉴与各类状态实体全部由模拟层创建。<br>异常 `ArgumentNullException`：content 或 options 为 null。<br>异常 `ContentException`：内容表未通过运行期校验。 |
| `SimulationLoadResult Load(IContent content, string save, long realNowUnixMs)` | 从存档文本读档；失败时返回 [`SimulationLoadResult.IsSuccess`](api.md#simulationloadresult) 为 false，不抛异常。<br>参数 `content`：读档使用的全部内容表。<br>参数 `save`：[`ISimulation.Save`](api.md#isimulation) 产生的文本。<br>参数 `realNowUnixMs`：宿主当前真实时间（Unix 毫秒）。读档后立即按「存档时刻 → 现在」做一次追赶结算，结果见 [`SimulationLoadResult.CatchUp`](api.md#simulationloadresult)。<br>异常 `ArgumentNullException`：content 或 save 为 null。 |

### `NewGameOptions`

```csharp
public sealed class NewGameOptions
```

创建新档的参数。

| 成员 | 说明 |
|---|---|
| `NewGameOptions(long startRealUnixMs)` | 构造参数。<br>参数 `startRealUnixMs`：新档的真实时间锚点（Unix 毫秒，UTC）。 |
| `long StartRealUnixMs { get; init; }` | 新档的真实时间锚点（Unix 毫秒，UTC）；之后由 [`ISimulation.Update`](api.md#isimulation) 推进。 |

### `SimulationLoadResult`

```csharp
public sealed class SimulationLoadResult
```

读档结果。失败时 [`SimulationLoadResult.IsSuccess`](api.md#simulationloadresult) 为 false，不抛异常。

| 成员 | 说明 |
|---|---|
| `SimulationLoadResult(ISimulation? simulation, SaveError error, string message, IReadOnlyList<string> warnings, TickAdvanceResult catchUp)` | 构造结果。 |
| `ISimulation? Simulation { get; }` | 读档成功时的模拟实例；失败时为 null。 |
| `bool IsSuccess { get; }` | 是否读档成功。 |
| `SaveError Error { get; }` | 失败类别；成功时为 [`SaveError.None`](api.md#saveerror)。 |
| `string Message { get; }` | 面向开发者的诊断文本，不面向玩家。 |
| `IReadOnlyList<string> Warnings { get; }` | 读档成功但有偏差时的提示：例如存档里的 mod 组件已不存在、某个 mod 系统被禁用。 读档失败时为空。 |
| `TickAdvanceResult CatchUp { get; }` | 读档时按「存档时刻 → 当前真实时间」做的追赶结算结果：离开得够久就是一次挂机结算，否则是逐 tick 模拟。 读档失败时为默认值。 |

### `TickAdvanceResult`

```csharp
public readonly struct TickAdvanceResult
```

一次 [`ISimulation.Update`](api.md#isimulation) 的结果。

| 成员 | 说明 |
|---|---|
| `TickAdvanceResult(int ticksRun, long realElapsedMs, bool offline, bool clockRolledBack, long offlineTicks, int offlineMatured)` | 构造结果。 |
| `int TicksRun { get; }` | 本次逐 tick 完整模拟的 tick 数；挂机结算或时钟回拨时为 0。 |
| `long RealElapsedMs { get; }` | 本次调用距上次调用经过的真实毫秒数（回拨时为负）。 |
| `bool Offline { get; }` | 本次是否按挂机结算（只积分自然生长，不推进日历）。 |
| `bool ClockRolledBack { get; }` | 宿主时钟是否回拨超过容忍度；为 true 时本次没有推进任何 tick。 |
| `long OfflineTicks { get; }` | 挂机结算折算出的 tick 数（已按封顶值截断）；非挂机时为 0。 |
| `int OfflineMatured { get; }` | 挂机结算期间成熟的作物株数；非挂机时为 0。 |

### `Snapshot`

```csharp
public readonly struct Snapshot
```

覆盖全部组件的规范快照：用于确定性校验、回放比对与存档指纹。

同一份内容、同一串命令与同一串 tick 必然得到相同的 [`Snapshot.Hash`](api.md#snapshot) 与 [`Snapshot.Canonical`](api.md#snapshot)。

| 成员 | 说明 |
|---|---|
| `Snapshot(long tick, ulong hash, int entityCount, string canonical)` | 构造快照。 |
| `long Tick { get; }` | 快照对应的绝对 tick。 |
| `ulong Hash { get; }` | 规范文本的 FNV-1a 64 哈希。 |
| `int EntityCount { get; }` | 快照覆盖的实体数。 |
| `string Canonical { get; }` | 规范文本：每个实体一行，字段按组件类型名与字段声明顺序排列，数值用不变文化输出。 文本格式是实现细节，不保证跨版本稳定；跨版本比较请只用 [`Snapshot.Hash`](api.md#snapshot) 判定「是否相同」。 |

### `SimApiVersion`

```csharp
public readonly struct SimApiVersion
```

契约版本：上层用它判断模拟层实现是否与自己的编译期假设一致。

主版本不同 = 破坏性变更（上层必须改代码）；次版本不同 = 只增不改（新增命令、事件、只读成员）；
修订号不同 = 实现修正，契约不变。

| 成员 | 说明 |
|---|---|
| `SimApiVersion(int major, int minor, int patch)` | 构造版本。 |
| `static SimApiVersion Current { get; }` | 当前契约版本。 |
| `int Major { get; }` | 主版本：破坏性变更时递增。 |
| `int Minor { get; }` | 次版本：向后兼容的增量。 |
| `int Patch { get; }` | 修订号：实现修正。 |
| `string ToString()` | 形如 `1.0.0` 的文本。 |

### `ModSystemFailure`

```csharp
public sealed class ModSystemFailure
```

一条被禁用的 mod 系统记录。

| 成员 | 说明 |
|---|---|
| `ModSystemFailure(string systemId, string reason, long tick)` | 构造记录。 |
| `string SystemId { get; }` | mod 系统 id（`<modId>:<name>`）。 |
| `string Reason { get; }` | 禁用原因（诊断文本，不面向玩家）。 |
| `long Tick { get; }` | 被禁用的 tick。 |

## 命令、事件与系统顺序

### `ICommand`

```csharp
public interface ICommand
```

玩家或上层发起的一次意图。命令是不可变数据，只带参数；判定与效果全部在模拟层。

每条命令是一个 `sealed record`，定义在 `Funfun.Sim.Commands` 命名空间。
模拟层按运行时类型分派，不要求命令实现任何成员。

命令里的内容引用一律用字符串 id（`cropId`、`buildingId` 等），
实体引用用 [`EntityId`](api.md#entityid)；模拟层在执行时解析并校验。

### `ISimEvent`

```csharp
public interface ISimEvent
```

模拟层对外广播的一条事件：某件事在某个 tick 发生了。上层用它驱动表现（动画、音效、提示）。

每种事件是一个只读结构体，定义在 `Funfun.Sim.Events` 命名空间；上层用模式匹配取出具体类型。

事件只描述「发生了什么」，不携带面向玩家的文案；文案由上层按事件里的句柄与数值生成。

事件在产生时定型，携带的是当时的数值副本，之后不受世界继续演化的影响。

| 成员 | 说明 |
|---|---|
| `long Tick { get; }` | 事件发生时的绝对 tick。 |
| `long Seq { get; }` | 事件的全局序号：从 1 起单调递增，与事件日志共用同一个计数器，同一 tick 内按产生顺序递增。 上层可用它去重、排序或发现缺口。 |

### `CommandResult`

```csharp
public readonly struct CommandResult
```

命令结果。预期内的失败用 [`CommandResult.Error`](api.md#commandresult) 表达，不抛异常；模拟层不产出面向玩家的文案。

| 成员 | 说明 |
|---|---|
| `bool IsSuccess { get; }` | 命令是否生效。 |
| `CommandError Error { get; }` | 失败原因；成功时为 [`CommandError.None`](api.md#commanderror)。 |
| `long GoldDelta { get; }` | 本次命令造成的金币净变化（收入为正，支出为负）。 |
| `EntityId Entity { get; }` | 命令创建或指向的实体；没有时为 [`EntityId.None`](api.md#entityid)。 |
| `int Amount { get; }` | 命令产出的数量（单位数、头数、影响的地块数等；含义随命令而定）。 |
| `long Required { get; }` | 失败时缺少的数量（金币缺口或库存缺口）；不适用时为 0。 |
| `int Subject { get; }` | 失败时相关的内容句柄（缺少的原料、饲料、作物等）；不适用时为 -1。 |
| `static CommandResult Ok(long goldDelta = 0, EntityId entity = default, int amount = 0)` | 成功结果。 |
| `static CommandResult Fail(CommandError error, long required = 0, int subject = -1, EntityId entity = default)` | 失败结果。 |

### `CommandError`

命令失败原因。数值分组只为可读性，新增码只能追加到对应组的末尾。

| 成员 | 值 | 说明 |
|---|---|---|
| `None` | 0 | 成功。 |
| `UnknownContent` | 1 | 内容 id 在对应内容表里不存在。 |
| `UnknownEntity` | 2 | 实体不存在或已销毁。 |
| `InvalidArgument` | 3 | 参数非法（数量非正、坐标为负、枚举值越界等）。 |
| `InsufficientGold` | 10 | 金币不足；[`CommandResult.Required`](api.md#commandresult) 为缺口。 |
| `NotAPlot` | 20 | 目标不是可耕种地块。 |
| `PlotFallowed` | 21 | 地块处于撂荒状态。 |
| `PlotOccupied` | 22 | 地块上已有作物。 |
| `PlotClaimed` | 23 | 地块正被工人占用。 |
| `CropNotPlantable` | 24 | 作物不可播种（`plantable = false`）。 |
| `SeasonNotAllowed` | 25 | 当前季节不允许播种该作物。 |
| `CropLocked` | 26 | 作物未解锁（研究或执照未满足）。 |
| `NoCrop` | 27 | 目标地块上没有作物。 |
| `CropNotMature` | 28 | 作物尚未成熟。 |
| `PlotNotFallowed` | 29 | 地块没有撂荒，无需复耕。 |
| `HousingFull` | 40 | 住房容量已满。 |
| `AlreadyEquipped` | 41 | 工人已装备同款装备。 |
| `NotAWorker` | 42 | 目标实体不是工人。 |
| `OutOfBounds` | 60 | 坐标越出地图。 |
| `CellReserved` | 61 | 占地压到保留格（水塘、地块槽位）。 |
| `CellOccupied` | 62 | 占地压到已有建筑、工地、道路或山石。 |
| `NoBuildingAtCell` | 63 | 该格没有建筑或工地。 |
| `NoFreeCell` | 64 | 找不到可用的空地（可建或可铺路）。 |
| `NotARoad` | 65 | 该格不是道路。 |
| `NotGrass` | 66 | 该格不是可铺路的草地。 |
| `NoRoad` | 67 | 地图上没有道路。 |
| `BuildingLocked` | 68 | 建筑未解锁（执照未满足）。 |
| `BuildingRequired` | 80 | 缺少配方要求建成的建筑。 |
| `MissingIngredient` | 81 | 仓库缺少原料；[`CommandResult.Subject`](api.md#commandresult) 为原料作物句柄，[`CommandResult.Required`](api.md#commandresult) 为缺口。 |
| `InvalidRecipe` | 82 | 配方数据无效（原料组数不对、成品不存在等）。 |
| `RecipeLocked` | 83 | 配方未解锁（执照未满足）。 |
| `ItemOutOfStock` | 100 | 道具库存不足。 |
| `ItemCapReached` | 101 | 道具持有数已达上限。 |
| `NoCropInField` | 102 | 田里没有作物，道具不消耗。 |
| `AlreadyPurchased` | 120 | 这块地已经买过。 |
| `PreviousPlotMissing` | 121 | 必须先买前面的地块。 |
| `ObstacleInTheWay` | 122 | 地块槽位被山石压着，需要先清理。 |
| `NoObstacle` | 123 | 这块地没有山石。 |
| `AlreadyCleared` | 124 | 山石已经清理过。 |
| `AlreadyUnlocked` | 140 | 已经解锁。 |
| `PrerequisiteNotMet` | 141 | 前置研究未完成。 |
| `ConditionsNotMet` | 142 | 场所开放条件未满足。 |
| `AlreadyOpened` | 143 | 场所已经开放。 |
| `NoAnimals` | 160 | 没有这种动物的存栏。 |
| `FeedNotConfigured` | 161 | 这种动物不需要喂食。 |
| `MissingFeed` | 162 | 仓库缺少饲料；[`CommandResult.Subject`](api.md#commandresult) 为饲料作物句柄，[`CommandResult.Required`](api.md#commandresult) 为缺口。 |
| `NodeNotReady` | 180 | 采集点正在冷却或已采空。 |
| `SeasonClosed` | 181 | 当前季节不开放采集。 |
| `RequestNotAvailable` | 200 | 委托当前不可接（未上架、已接、已完成或已过期）。 |
| `NothingToDeliver` | 201 | 没有可交付的数量（需求已满足或仓库没有该作物）。 |
| `RequestNotAccepted` | 202 | 委托尚未接单，不能交付。 |
| `CropNotRequested` | 203 | 委托不要求这种作物。 |
| `ContestNotOpen` | 220 | 评鉴本月未开放。 |
| `NotEntered` | 221 | 尚未报名。 |
| `AlreadyJudged` | 222 | 本月已经提交过作品。 |
| `NotEnoughProduce` | 223 | 仓库里没有足够的参赛作物。 |
| `NoActiveOrder` | 240 | 当前没有有效订单。 |
| `OrderAlreadyFulfilled` | 241 | 当前订单已经交货。 |
| `NotEnoughStock` | 242 | 仓库数量不足；[`CommandResult.Required`](api.md#commandresult) 为缺口。 |
| `AlreadyInvested` | 260 | 已经入股且该公司不允许追加入股。 |
| `StoryNotAvailable` | 280 | 剧情尚未到出现月份。 |
| `StoryResolved` | 281 | 剧情已经结束。 |
| `InvalidChoice` | 282 | 选项下标越界。 |
| `TourNotFound` | 300 | 观光点尚未发现。 |
| `TourOnCooldown` | 301 | 观光点还在冷却中。 |
| `AlreadyOwned` | 320 | 同一车型只能买一辆。 |
| `MaxLevel` | 321 | 车辆已满级。 |
| `NotAVehicle` | 322 | 目标实体不是车辆。 |
| `SkillAlreadyGranted` | 340 | 技能已经拥有。 |
| `SkillNotInShop` | 341 | 技能当前不在商店货架上。 |
| `InvalidSpeed` | 360 | 不是合法的加速档位。 |

### `SystemIds`

```csharp
public static class SystemIds
```

内置系统 id 与固定执行顺序：一个 tick 内按 [`SystemIds.All`](api.md#systemids) 的顺序依次执行。

顺序写死是确定性的前提：同一 tick 内的状态变化只取决于这个序列，与 mod 加载顺序无关。

mod 系统只能挂在某个内置系统的 `before:<systemId>` 或 `after:<systemId>`；
同一挂点内按 `(priority, modId, systemId)` 排序。id 区分大小写。

玩家命令在调用时立即生效，不进 tick 队列，因此没有命令挂点；命令造成的变化从下一个 tick 起对 mod 系统可见。

| 常量 | 值 | 说明 |
|---|---|---|
| `TimeAdvance` | `"time.advance"` | 推进 tick、解析日历边界，产生日/月/年开始事件。 |
| `WeatherWeek` | `"weather.week"` | 进入新周时结算天气与灾害。 |
| `PestDaily` | `"pest.daily"` | 每日害虫判定与到期清除。 |
| `DeliveryAdvance` | `"delivery.advance"` | 生成当天的顾客订单，过期昨天的订单。 |
| `RequestRefresh` | `"request.refresh"` | 委托上架与过期。 |
| `ContestRefresh` | `"contest.refresh"` | 评鉴月度重置与开放。 |
| `StoryRefresh` | `"story.refresh"` | 剧情到月上架。 |
| `SkillShopRefresh` | `"skillshop.refresh"` | 技能商店货架到期刷新。 |
| `EventMonthly` | `"event.monthly"` | 月度事件触发。 |
| `DelayedFire` | `"delayed.fire"` | 延迟事件到期。 |
| `WaterSettle` | `"water.settle"` | 水分周期结算、干旱与涝害累计与致死。 |
| `CropBonus` | `"crop.bonus"` | 道具加成的保持、衰减与移除。 |
| `WorkerAssign` | `"worker.assign"` | 工人找活与派工。 |
| `WorkerMove` | `"worker.move"` | 工人与车辆移动（共用一张阻挡表），车辆到仓卸货。 |
| `WorkerWork` | `"worker.work"` | 工人作业：播种、打理、收获与装车。 |
| `WorkerLunch` | `"worker.lunch"` | 工人午饭。 |
| `CropGrowth` | `"crop.growth"` | 自然生长（世界里没有工人时由它推进作物）。 |
| `BuildingAdvance` | `"building.advance"` | 工地完工。 |
| `FactoryAdvance` | `"factory.advance"` | 加工产出入仓。 |
| `AnimalAdvance` | `"animal.advance"` | 动物产出入仓。 |
| `GatherRegrow` | `"gather.regrow"` | 采集点再生。 |
| `VisitorAdvance` | `"visitor.advance"` | 开园、游客到访、排队、购物与离园。 |
| `CharacterAdvance` | `"character.advance"` | 角色到访。 |
| `TourDiscover` | `"tour.discover"` | 观光点发现。 |
| `EconomyMonthly` | `"economy.monthly"` | 月末财务、观光门票与投资分红。 |
| `RankingAdvance` | `"ranking.advance"` | 农场价值分、农场榜与作物产量榜结算。 |

| 成员 | 说明 |
|---|---|
| `static IReadOnlyList<string> All { get; }` | 全部内置系统 id，按执行顺序。 |
| `static bool IsBuiltIn(string systemId)` | 是否是内置系统 id。 |

## 异常与读档错误

### `SimException`

```csharp
public class SimException : ISerializable
```

模拟层所有异常的基类。预期内的失败（命令被拒绝、读档失败）不抛异常，用结果类型表达。

| 成员 | 说明 |
|---|---|
| `SimException(string message)` | 构造异常。 |
| `SimException(string message, Exception inner)` | 构造带内部异常的异常。 |

### `WorldException`

```csharp
public sealed class WorldException : ISerializable
```

世界查询被误用：读取了实体没有的组件、实体已销毁、组件类型不是约定的 struct 等。
属于编程错误，不是游戏规则里的失败。

| 成员 | 说明 |
|---|---|
| `WorldException(string message)` | 构造异常。 |

### `ContentException`

```csharp
public sealed class ContentException : ISerializable
```

内容表未通过运行期校验（例如创建新档时发现内容自相矛盾）。

| 成员 | 说明 |
|---|---|
| `ContentException(IReadOnlyList<ContentIssue> issues)` | 构造异常。 |
| `IReadOnlyList<ContentIssue> Issues { get; }` | 导致失败的全部内容问题。 |

### `SaveException`

```csharp
public sealed class SaveException : ISerializable
```

存档编码或解码失败。[`ISimulationFactory.Load`](api.md#isimulationfactory) 捕获它并转成 [`SimulationLoadResult`](api.md#simulationloadresult)。

| 成员 | 说明 |
|---|---|
| `SaveException(SaveError error, string message)` | 构造异常。 |
| `SaveError Error { get; }` | 失败类别。 |

### `SaveError`

读档失败的原因。

| 成员 | 值 | 说明 |
|---|---|---|
| `None` | 0 | 没有错误。 |
| `Malformed` | 1 | 存档文本不是合法的存档（JSON 无法解析、缺少必需段、字段类型不对）。 |
| `ChecksumMismatch` | 2 | 校验和不匹配（存档被截断或改动）。 |
| `SchemaTooNew` | 3 | 存档的格式版本比当前模拟层新。 |
| `IncompatibleContent` | 4 | 存档引用的内容与当前内容表不兼容（内容格式版本不同，或必需的 id 在表里不存在）。 |

## 世界、组件与实体

### `IWorldView`

```csharp
public interface IWorldView
```

只读世界视图：按组件类型查询实体与组件数据。上层只能通过它读状态，不能写。

查询结果按实体 id 升序返回；同一世界、同一 tick 下结果稳定可复现。
泛型参数必须是 `struct` 组件；读取到的是组件副本。

| 成员 | 说明 |
|---|---|
| `int EntityCount { get; }` | 世界里的实体总数。 |
| `IReadOnlyList<string> DynamicComponentIds { get; }` | 已注册的 mod 动态组件 id（按 id 序数排序）。 |
| `bool Exists(EntityId entity)` | 实体是否存在。 |
| `bool Has<T>(EntityId entity) where T : struct, IComponent` | 实体是否带有该组件。 |
| `T Get<T>(EntityId entity) where T : struct, IComponent` | 读取组件；实体没有该组件时抛 [`WorldException`](api.md#worldexception)。 |
| `bool TryGet<T>(EntityId entity, out T component) where T : struct, IComponent` | 尝试读取组件。 |
| `int Count<T>() where T : struct, IComponent` | 带有该组件的实体数量。 |
| `IReadOnlyList<EntityId> EntitiesWith<T>() where T : struct, IComponent` | 带有该组件的全部实体（id 升序）。 |
| `IReadOnlyList<EntityId> EntitiesWith<T1, T2>() where T1 : struct, IComponent where T2 : struct, IComponent` | 同时带有两个组件的全部实体（id 升序）。 |
| `IReadOnlyList<EntityId> EntitiesWith<T1, T2, T3>() where T1 : struct, IComponent where T2 : struct, IComponent where T3 : struct, IComponent` | 同时带有三个组件的全部实体（id 升序）。 |
| `bool TryFirst<T>(out EntityId entity) where T : struct, IComponent` | 取第一个带该组件的实体（id 最小者）；用于单例组件。 |
| `bool TryFind<T>(int key, out EntityId entity) where T : struct, IKeyedComponent` | 按单键查带键组件的实体。 |
| `bool TryFind<T>(int keyA, int keyB, out EntityId entity) where T : struct, IPairKeyedComponent` | 按双键查带键组件的实体。 |
| `bool HasDynamic(string componentId, EntityId entity)` | 实体是否带有该 mod 动态组件。 |
| `bool TryGetDynamic(string componentId, EntityId entity, out DynamicRow row)` | 读取 mod 动态组件的一行；字段顺序与 `ModComponentSchema.Fields` 一致。 |
| `IReadOnlyList<EntityId> EntitiesWithDynamic(string componentId)` | 带有该 mod 动态组件的全部实体（id 升序）。 |

### `DynamicRow`

```csharp
public readonly struct DynamicRow
```

mod 动态组件的一行数据。字段只有 `int` / `long` / `bool` 三种，
统一以 `long` 存放（bool 存 0/1）。

| 成员 | 说明 |
|---|---|
| `DynamicRow(long[] values)` | 用一行值构造。 |
| `int FieldCount { get; }` | 字段数。 |
| `long this[int index]` | 按下标读字段值。 |
| `ReadOnlySpan<long> AsSpan()` | 整行值（按字段声明顺序）。 |

### `IComponent`

```csharp
public interface IComponent
```

组件标记。组件是无状态的纯数据结构（struct），只描述一个实体的某一方面。

组件字段约定：时长一律用 tick；引用内容一律用内容句柄（表内下标）；
引用其他实体一律用 [`EntityId`](api.md#entityid)；金币与进度用 `long`。

### `IKeyedComponent`

```csharp
public interface IKeyedComponent : IComponent
```

带单键的组件：同一组件类型下 [`IKeyedComponent.Key`](api.md#ikeyedcomponent) 唯一，世界据此维护「键 → 实体」索引。

| 成员 | 说明 |
|---|---|
| `int Key { get; }` | 组件的键（通常是内容句柄）。 |

### `IPairKeyedComponent`

```csharp
public interface IPairKeyedComponent : IComponent
```

带双键的组件：[`IPairKeyedComponent.KeyA`](api.md#ipairkeyedcomponent) 与 [`IPairKeyedComponent.KeyB`](api.md#ipairkeyedcomponent) 的组合唯一（例如「委托 × 作物」）。

| 成员 | 说明 |
|---|---|
| `int KeyA { get; }` | 第一键。 |
| `int KeyB { get; }` | 第二键。 |

### `EntityId`

```csharp
public readonly struct EntityId
```

实体 id：世界里一个实体的稳定标识。

id 由世界分配，从 1 起单调递增；实体销毁后 id 不复用，因此上层可以安全地跨帧持有。

[`EntityId.None`](api.md#entityid)（0）表示「没有实体」。组件里用 [`EntityId.None`](api.md#entityid) 而不是 -1 表示空引用。

| 成员 | 说明 |
|---|---|
| `EntityId(int value)` | 构造实体 id。<br>异常 `ArgumentOutOfRangeException`：value 为负数。 |
| `static EntityId None { get; }` | 空引用。 |
| `int Value { get; }` | id 数值（0 表示空引用）。 |
| `bool IsNone { get; }` | 是否为空引用。 |
| `string ToString()` | 形如 `e12` 的诊断文本。 |

## 时间与空间

### `ICalendar`

```csharp
public interface ICalendar
```

游戏日历：把绝对 tick 解析成年/月/周/时:分/季节，并提供边界判定。
全部参数来自 `time.json`；0 tick = 第 0 年 1 月第 0 周 00:00。

「周」等于一个 24 小时日循环（[`ICalendar.TicksPerWeek`](api.md#icalendar) == [`ICalendar.TicksPerDay`](api.md#icalendar)），
不是现实七天。日历只认 tick；真实时间只通过 [`ICalendar.TicksFromRealMs`](api.md#icalendar) 换算成 tick 数。

| 成员 | 说明 |
|---|---|
| `int RealMsPerTick { get; }` | 一个 tick 对应的真实毫秒数（由 `time.real_ms_per_tick` 决定）。 |
| `int GameSecondsPerTick { get; }` | 一个 tick 推进的游戏秒数（只用于显示与文案）。 |
| `int TicksPerHour { get; }` | 一小时的 tick 数（[`ICalendar.TicksPerDay`](api.md#icalendar) / [`ICalendar.HoursPerDay`](api.md#icalendar)）。 |
| `int TicksPerDay { get; }` | 一天的 tick 数。 |
| `int TicksPerWeek { get; }` | 一周的 tick 数（等于 [`ICalendar.TicksPerDay`](api.md#icalendar)）。 |
| `int TicksPerMonth { get; }` | 一月的 tick 数。 |
| `int TicksPerYear { get; }` | 一年的 tick 数。 |
| `int HoursPerDay { get; }` | 一天的小时数。 |
| `int WeeksPerMonth { get; }` | 一月的周数。 |
| `int MonthsPerYear { get; }` | 一年的月数。 |
| `int GameSecondsPerDay { get; }` | 一天的游戏秒数。 |
| `int NightStartHour { get; }` | 夜晚开始小时（只供表现层使用）。 |
| `int NightEndHour { get; }` | 夜晚结束小时（只供表现层使用）。 |
| `GameDate Resolve(long tick)` | 把绝对 tick 解析成日历；tick 为负时抛 `ArgumentOutOfRangeException`。 |
| `long DayIndex(long tick)` | 绝对日序号（tick / [`ICalendar.TicksPerDay`](api.md#icalendar)）。 |
| `long WeekIndex(long tick)` | 绝对周序号（tick / [`ICalendar.TicksPerWeek`](api.md#icalendar)）。 |
| `long MonthIndex(long tick)` | 绝对月序号（tick / [`ICalendar.TicksPerMonth`](api.md#icalendar)）。 |
| `long YearIndex(long tick)` | 绝对年序号（tick / [`ICalendar.TicksPerYear`](api.md#icalendar)）。 |
| `int HourOfDay(long tick)` | 当天的小时（0..[`ICalendar.HoursPerDay`](api.md#icalendar)-1）。 |
| `int SeasonOfMonth(int month)` | 月份对应的季节下标（0 春 / 1 夏 / 2 秋 / 3 冬）。 |
| `int WeatherSlot(long tick)` | 天气硬表槽位：`month * weeks_per_month + weekOfMonth`。 |
| `long TicksFromRealMs(long realMs)` | 把真实毫秒换算成 tick 数（向下取整，负数按 0 计）。 |
| `bool IsHourBoundary(long tick)` | 该 tick 是否恰好是整点边界。 |
| `bool IsDayBoundary(long tick)` | 该 tick 是否恰好是日/周边界。 |
| `bool IsMonthBoundary(long tick)` | 该 tick 是否恰好是月边界。 |
| `bool IsYearBoundary(long tick)` | 该 tick 是否恰好是年边界。 |
| `bool CrossesHour(long fromTick, long toTick)` | 两个 tick 之间是否跨过小时边界。 |
| `bool CrossesDay(long fromTick, long toTick)` | 两个 tick 之间是否跨过日/周边界。 |
| `bool CrossesMonth(long fromTick, long toTick)` | 两个 tick 之间是否跨过月边界。 |
| `bool CrossesSeason(long fromTick, long toTick)` | 两个 tick 之间是否跨过季节边界。 |
| `bool IsNight(long tick)` | 该 tick 是否处于夜晚（只供表现层使用）。 |

### `GameDate`

```csharp
public readonly struct GameDate
```

某个绝对 tick 解析出的游戏日历。全部字段由 [`ICalendar.Resolve`](api.md#icalendar) 计算。

年、月、周、时、分都是从 0 起算的下标（[`GameDate.Month`](api.md#gamedate) = 0 表示 1 月），显示时加 1。
「周」等于一个 24 小时日循环，不是现实七天。

| 成员 | 说明 |
|---|---|
| `GameDate(long tick, int year, int month, int weekOfMonth, int hour, int minute, int seasonIndex, int secondOfDay)` | 构造日历值。 |
| `long Tick { get; }` | 被解析的绝对 tick。 |
| `int Year { get; }` | 年序号（从 0 起）。 |
| `int Month { get; }` | 年内月序号（0..[`ICalendar.MonthsPerYear`](api.md#icalendar)-1）。 |
| `int WeekOfMonth { get; }` | 月内周序号（0..[`ICalendar.WeeksPerMonth`](api.md#icalendar)-1）。 |
| `int Hour { get; }` | 当天小时（0..[`ICalendar.HoursPerDay`](api.md#icalendar)-1）。 |
| `int Minute { get; }` | 小时内分钟（0..59）。 |
| `int SeasonIndex { get; }` | 季节下标（0 春 / 1 夏 / 2 秋 / 3 冬）。 |
| `int SecondOfDay { get; }` | 当天已过的游戏秒数（0..[`ICalendar.GameSecondsPerDay`](api.md#icalendar)-1）。 |
| `string ToString()` | 形如 `Y0 M1 W1 00:00` 的诊断文本（月份与周从 1 起显示）。 |

### `GridPoint`

```csharp
public readonly struct GridPoint
```

格坐标：x 向右、y 向下，原点在左上角，与屏幕坐标方向一致。

| 成员 | 说明 |
|---|---|
| `GridPoint(int x, int y)` | 构造坐标。 |
| `int X { get; }` | 列。 |
| `int Y { get; }` | 行。 |
| `string ToString()` | 形如 `(3,7)` 的诊断文本。 |

## 规则查询

### `IRules`

```csharp
public interface IRules
```

只读规则查询：把模拟层的纯计算暴露给上层，用于界面预览与显示。
上层不得自行重算这些值；所有数值与模拟层内部结算使用同一套公式。

| 成员 | 说明 |
|---|---|
| `IWorldView World { get; }` | 世界视图。 |
| `IContent Content { get; }` | 内容表。 |
| `ICalendar Calendar { get; }` | 日历。 |
| `long Tick { get; }` | 计算所依据的 tick。 |
| `GameDate Date { get; }` | 当前日历。 |
| `IPriceRules Price { get; }` | 售价与卖货结算。 |
| `ICropRules Crops { get; }` | 作物、播种与收获预估。 |
| `IGrowthRules Growth { get; }` | 生长、水分与工量。 |
| `IFieldRules Field { get; }` | 地块、建筑与组合加成。 |
| `IWorkerRules Workers { get; }` | 工人与住房。 |
| `IUnlockRules Unlocks { get; }` | 执照、研究与场所的解锁判定。 |
| `ISkillRules Skills { get; }` | 技能。 |
| `IInventoryRules Inventory { get; }` | 仓库与道具库存。 |
| `IEconomyRules Economy { get; }` | 金币、周期性收入与委托进度。 |
| `IRankingRules Rankings { get; }` | 排行榜。 |
| `ITourRules Tours { get; }` | 观光与角色。 |
| `IContestRules Contests { get; }` | 评鉴。 |
| `IProductionRules Production { get; }` | 畜牧、采集与车辆。 |
| `IMapRules Map { get; }` | 地图、道路与寻路。 |

### `RuleUnits`

```csharp
public static class RuleUnits
```

规则计算共用的单位常量。

| 常量 | 值 | 说明 |
|---|---|---|
| `BasisPoints` | `10000` | 万分比基数（10000 = 1 倍）。 |
| `ProgressPerTick` | `1000000` | 进度单位：满效率 1 tick = `1_000_000`。工量与生长进度共用这一单位 （原「100 工量 = 1 满效率 tick」）。 |

### `IPriceRules`

```csharp
public interface IPriceRules
```

售价规则。所有渠道共用同一条单价链：
基础价（含夺冠加价）→ 三选一互斥（冻结加价 / 口味加成 / 品质倍率）→ 全局售价加成 → 渠道加价。

| 成员 | 说明 |
|---|---|
| `long BasePrice(int cropHandle)` | 基础售价：作物售价加上已夺冠评鉴的加价。 |
| `long ContestBonus(int cropHandle)` | 评鉴夺冠带来的加价合计（金额）。 |
| `int SaleBonusBp(int cropHandle)` | 全局售价加成（万分比）：研究、投资、场所、组合、技能之和，含作物专属研究。 |
| `long UnitPrice(in BarnSlot stack)` | 仓库一摞货的单价（三选一互斥后乘全局售价加成）。 |
| `long RetailUnitPrice(in BarnSlot stack)` | 游客零售单价：[`IPriceRules.UnitPrice`](api.md#ipricerules) 再乘场所零售加价。 |
| `long SaleValue(in BarnSlot stack, int units)` | 按标价卖出若干单位的收入。 |
| `long DeliveryPay(int customerHandle, int cropHandle, long goodsGold)` | 顾客订单结算：货物金额 + 顾客加成 + 顾客口味溢价。 |
| `long SellValue(int cropHandle, int units, int quality = -1)` | 按默认扣货顺序从仓库卖出这些单位的收入；库存不足时按现有库存计。 |
| `long DeliveryPayout(int customerHandle, int cropHandle, int units)` | 按默认扣货顺序向顾客订单交付这些单位的收入；库存不足时按现有库存计。 |

### `ICropRules`

```csharp
public interface ICropRules
```

作物规则：播种条件与收获预估。

| 成员 | 说明 |
|---|---|
| `bool IsPlantable(int cropHandle, int seasonIndex)` | 作物在指定季节是否可种（只看数据：可种标记与季节表）。 |
| `bool CanPlant(EntityId plot, int cropHandle)` | 地块现在能否播种该作物（地块状态、季节或全季组合、解锁）。 |
| `int ConnectCount(EntityId plot, int cropHandle)` | 8 邻接连片的同种作物数量（含自身）。 |
| `int HarvestUnits(EntityId plot, int cropHandle)` | 按当前局面预估一次收获的产量。 |
| `int HarvestQuality(EntityId plot, int cropHandle)` | 按当前局面预估一次收获的品质（0..4）。 |
| `int HarvestPriceBonus(EntityId plot, int cropHandle)` | 按当前局面预估收获时冻结进仓库的加价（金额）。 |
| `int StageCount(int cropHandle)` | 作物生长阶段数。 |
| `int StageWorkload(int cropHandle, int stage)` | 某阶段的标准工量（工量单位，100 = 1 满效率 tick）。 |
| `int MinStageWorkload(int cropHandle, int stage)` | 某阶段不受力量影响的最低工量。 |
| `int HarvestWorkload(int cropHandle, int power)` | 按工人力量缩短后的收获工量。 |
| `long SowRequirement(int cropHandle)` | 播种所需的总进度。 |

### `IGrowthRules`

```csharp
public interface IGrowthRules
```

生长与水分规则。

| 成员 | 说明 |
|---|---|
| `bool IsGrowthOwnedByWorkers()` | 世界里是否存在工人（存在时生长归工人，当前所有权口径）。 |
| `long StageRequirement(int cropHandle, int stage)` | 当前所有权下，作物某阶段所需的总进度。 |
| `long NaturalRate(EntityId plot)` | 自然生长速率：每 tick 获得的进度（受天气、浇水窗口、技能影响）。 |
| `long WorkRate(EntityId worker, EntityId plot, WorkKind task)` | 工人作业速率：每 tick 获得的进度（打理受天气、虫害、装备影响）。 |
| `long TicksToMature(EntityId plot)` | 自然生长下预计还要多少 tick 成熟；已成熟返回 0；速率恒为 0 返回 -1。 |
| `int EffectiveWater(EntityId plot)` | 有效水分：作物水分加上建筑与组合的水分加成，封顶到水分上限。 |
| `int WaterDelta()` | 每次水分结算的增量（天气水分 + 季节偏移）。 |
| `int HealthState(EntityId plot, int cropHandle)` | 作物当前的水分健康状态（0 正常 / 1 干旱 / 2 涝害），按有效水分判定。 |
| `long WaterWindowTicks()` | 浇水窗口时长（tick，含技能加成）。 |

### `IFieldRules`

```csharp
public interface IFieldRules
```

地块、建筑与组合规则。

| 成员 | 说明 |
|---|---|
| `bool IsReservedCell(int x, int y)` | 该格是否是保留格（水塘、地块槽位）：不可建、不可铺路。 |
| `bool IsOccupiedCell(int x, int y)` | 该格是否已被占用（建筑、工地、道路、山石、耕地）。 |
| `bool IsWalkable(int x, int y)` | 该格是否可通行。 |
| `int GroundPowerAt(int x, int y)` | 覆盖或 8 邻接该格的建筑提供的地力（封顶 100）。 |
| `int SeasonBonusPercentAt(int x, int y, int seasonIndex)` | 覆盖或 8 邻接该格的建筑与组合提供的当季产量加成（百分比，封顶 100）。 |
| `int CombinationQuantityPercentAt(int x, int y)` | 覆盖或 8 邻接该格的建筑提供的组合产量加成（百分比）。 |
| `int PricePercentAt(int x, int y)` | 覆盖或 8 邻接该格的建筑提供的售价加成（百分比）。 |
| `int TastePercentAt(int x, int y, int tasteIndex)` | 覆盖或 8 邻接该格的建筑提供的口味加成（百分比）。 |
| `int WaterBonusAt(int x, int y)` | 覆盖或 8 邻接该格的建筑提供的水分加成（点值）。 |
| `bool AllSeasonAt(int x, int y)` | 该格是否因组合获得全季生长。 |
| `int BuildingCount()` | 已建成建筑数（工地不计）。 |
| `int SiteCount()` | 在建工地数。 |
| `bool HasBuilding(int buildingHandle)` | 是否建过某种建筑。 |
| `int ActiveCombinationCount()` | 当前生效的组合数量。 |
| `int ActiveSaleBonusBp()` | 生效组合提供的全局售价加成（万分比，每条组合只计一次）。 |
| `int MoveBonus()` | 全部已建成建筑提供的每 tick 额外移动格数。 |
| `int HarvestBonusBp()` | 全部已建成建筑提供的收获量加成（万分比）。 |
| `int PopularOf(EntityId building)` | 某栋建筑的人气（含组合与内置物件加成）。 |
| `int AppealOf(EntityId building)` | 某栋建筑的吸引力（含组合与内置物件加成）。 |
| `bool HasEffectNear(BuildingEffect effect, int x, int y)` | 该格覆盖或 8 邻接的建筑里是否有指定效果。 |

### `IWorkerRules`

```csharp
public interface IWorkerRules
```

工人与住房规则。

| 成员 | 说明 |
|---|---|
| `int HousingCapacity()` | 住房容量（基础容量 + 已建成建筑的住房）。 |
| `int HousingUsed()` | 占用住房的工人数（机器人不计）。 |
| `bool HasHousingCapacity()` | 是否还有空房。 |
| `int WorkerCount()` | 在岗工人总数。 |
| `long TotalWages()` | 全部在岗工人的月薪合计。 |
| `long TotalUpkeep()` | 全部已建成建筑的月维护费合计。 |
| `int PullPower(int power)` | 力量对应的牵引力（决定车辆实际载重）。 |

### `IUnlockRules`

```csharp
public interface IUnlockRules
```

解锁规则：执照、研究与场所。

| 成员 | 说明 |
|---|---|
| `bool IsCropAllowed(int cropHandle)` | 作物是否可用（研究与执照都满足）。 |
| `bool IsBuildingAllowed(int buildingHandle)` | 建筑是否可用（执照）。 |
| `bool IsRecipeAllowed(int recipeHandle)` | 加工配方是否可用（执照）。 |
| `bool IsCombinationAllowed(int recipeHandle)` | 组合配方是否可用（执照）。 |
| `bool IsLicenseUnlocked(int licenseHandle)` | 执照是否已解锁（含默认解锁）。 |
| `bool IsResearchUnlocked(int researchHandle)` | 研究是否已完成。 |
| `bool IsResearchPrerequisiteMet(int researchHandle)` | 研究的前置是否已完成。 |
| `bool IsPlaceOpened(int placeHandle)` | 场所是否已开放。 |
| `bool ArePlaceConditionsMet(int placeHandle)` | 场所的开放条件是否满足（不看金币）。 |
| `int UnlockedLicenseCount()` | 已解锁执照数。 |
| `int UnlockedResearchCount()` | 已完成研究数。 |
| `int OpenedPlaceCount()` | 已开放场所数。 |

### `ISkillRules`

```csharp
public interface ISkillRules
```

技能规则。

| 成员 | 说明 |
|---|---|
| `SkillModifiers Modifiers { get; }` | 已拥有技能合成出的修饰器。 |
| `IReadOnlyList<int> Granted { get; }` | 已拥有的技能句柄（按获得顺序）。 |
| `int ShopSlotCount { get; }` | 技能商店的货架槽位数。 |
| `long ShopRefreshCost { get; }` | 手动刷新货架的费用。 |
| `bool IsGranted(int skillHandle)` | 是否拥有该技能。 |
| `int ShopSkillAt(int slot)` | 货架第 slot 槽位上的技能句柄；空槽为 -1。 |
| `long ShopPriceAt(int slot)` | 货架第 slot 槽位上的售价；空槽为 0。 |
| `bool IsShopSlotSold(int slot)` | 货架第 slot 槽位是否已售出。 |
| `long TicksUntilShopRefresh()` | 距离下次自动刷新还有多少 tick（0 表示当前 tick 就会刷新）。 |

### `IInventoryRules`

```csharp
public interface IInventoryRules
```

仓库与道具库存规则。

| 成员 | 说明 |
|---|---|
| `int CountUnits(int cropHandle)` | 仓库里某作物的总单位数（所有品质合计）。 |
| `int CountUnits(int cropHandle, int quality)` | 仓库里某作物某品质的单位数。 |
| `int CountItems(int itemHandle)` | 某道具的持有数。 |
| `long BarnValue()` | 仓库全部存货按标价估算的总价值。 |
| `int BarnSlotCount()` | 仓库摞数。 |

### `IEconomyRules`

```csharp
public interface IEconomyRules
```

经济规则：金币、周期性收入与委托进度。

| 成员 | 说明 |
|---|---|
| `long Gold { get; }` | 当前金币。 |
| `long InvestmentCost(int investmentHandle)` | 现在再入股一次某公司需要的金额。 |
| `long InvestmentDividend(int investmentHandle, int monthIndex)` | 某公司某月的分红（按当前份额）。 |
| `long MonthlyInvestmentIncome()` | 当前每月的投资分红合计。 |
| `long MonthlyTourismIncome()` | 当前每月的观光门票收入。 |
| `int MonthlyVisitors()` | 当前每月的观光访客数。 |
| `int DailyVisitors()` | 今天预计到访的游客数。 |
| `int VisitorSatisfaction()` | 当日的游客满意度（0..100）。 |
| `int AverageVisitorSatisfaction()` | 历史累计的游客平均满意度（0..100）。 |
| `int RequestProgressPercent(int requestHandle)` | 委托总进度（0..100）。 |
| `int RequestRemaining(int requestHandle, int cropHandle)` | 委托对某作物还差多少单位。 |
| `bool IsRequestCompleted(int requestHandle)` | 委托的需求是否已全部交齐。 |
| `int RequestRemainingMonths(int requestHandle)` | 委托距离截止还剩多少个月（向上取整；已过期为 0）。 |

### `IRankingRules`

```csharp
public interface IRankingRules
```

排行榜规则。

| 成员 | 说明 |
|---|---|
| `long FarmScore()` | 农场价值分。 |
| `int FarmRank()` | 农场价值分名次（1 = 第一）。 |
| `int TotalRanked()` | 参与排名的总数（玩家 + 对手）。 |
| `long BestFarmScore()` | 历史最佳价值分。 |
| `int CropRankingRank(int rankingHandle)` | 作物产量榜的当前名次（1..100；0 = 未上榜）。 |
| `int CropRankingBest(int rankingHandle)` | 作物产量榜的历史最佳名次。 |
| `long FarmRankingValue(int rankingHandle)` | 农场榜的当前数值；榜单类型未知时为 -1。 |
| `int FarmRankingRank(int rankingHandle)` | 农场榜的当前名次（1..999）。 |
| `int FarmRankingBest(int rankingHandle)` | 农场榜的历史最佳名次。 |

### `ITourRules`

```csharp
public interface ITourRules
```

观光与角色规则。

| 成员 | 说明 |
|---|---|
| `int TourScore(int tourHandle)` | 按当前局面预估某观光点的评分。 |
| `int TourAppeal()` | 已发现观光点的吸引力合计。 |
| `bool IsTourDiscovered(int tourHandle)` | 观光点是否已发现。 |
| `bool IsTourOnCooldown(int tourHandle)` | 观光点是否还在冷却中。 |
| `int FoundCount()` | 已发现的观光点数。 |
| `int FinishedCount()` | 已执行过的观光点数。 |
| `int AverageCharacterSatisfaction()` | 已发现角色的平均满足等级。 |

### `IContestRules`

```csharp
public interface IContestRules
```

评鉴规则。

| 成员 | 说明 |
|---|---|
| `bool IsOpen(int contestHandle)` | 评鉴本月是否开放。 |
| `bool IsEntered(int contestHandle)` | 是否已报名。 |
| `bool IsJudged(int contestHandle)` | 本月是否已提交作品。 |
| `int RivalScore(int contestHandle, int monthIndex, int rivalIndex)` | 某月第 N 个对手的分数。 |
| `int RankOf(int contestHandle, int monthIndex, int playerScore)` | 某月玩家分数对应的名次（1 = 第一）。 |
| `int CropPopularBonus(int cropHandle)` | 夺冠作物的人气加成合计。 |

### `IProductionRules`

```csharp
public interface IProductionRules
```

畜牧、采集与车辆规则。

| 成员 | 说明 |
|---|---|
| `int AnimalCount(int animalHandle)` | 某种动物的存栏头数。 |
| `int HungryAnimalCount(int animalHandle)` | 某种动物里处于饥饿停产状态的头数。 |
| `long FeedUnitsNeeded(int animalHandle)` | 喂饱某种动物的全部饥饿存栏需要的饲料单位数。 |
| `bool IsNodeReady(int nodeHandle)` | 采集点现在能不能采。 |
| `int NodeRemaining(int nodeHandle)` | 采集点本轮还剩几次可采。 |
| `long NodeTicksUntilRegrow(int nodeHandle)` | 采集点距离补满还有多少 tick；不再生时为 -1。 |
| `int VehicleCapacity(EntityId vehicle)` | 车辆当前等级下的载重（单位）。 |
| `long VehicleUpgradeCost(EntityId vehicle)` | 车辆升到下一级的费用；已满级时为 -1。 |

### `IMapRules`

```csharp
public interface IMapRules
```

地图、道路与寻路规则。

| 成员 | 说明 |
|---|---|
| `bool IsInBounds(int x, int y)` | 坐标是否在地图内。 |
| `bool IsRoad(int x, int y)` | 该格是否是道路。 |
| `int RoadMask(int x, int y)` | 该格 8 邻接的道路位掩码（bit i 对应第 i 个邻居，顺序 N、NE、E、SE、S、SW、W、NW）。 |
| `int RoadCount()` | 道路总数。 |
| `bool IsPlotSlot(int x, int y)` | 该格是否是地块槽位。 |
| `int PlotSlotIndex(int x, int y)` | 该格对应的地块槽位下标；不是槽位返回 -1。 |
| `GridPoint PlotSlotCell(int slotIndex)` | 地块槽位对应的格。 |
| `GridPoint QueueCell(int queueIndex)` | 游客队列第 N 位的格。 |
| `IReadOnlyList<GridPoint> FindPath(GridPoint from, GridPoint to)` | 寻路：返回含起点与终点的路径；无路可走时返回空列表。代价正交 10、对角 14，禁穿角。 |
| `int PathCost(IReadOnlyList<GridPoint> path)` | 路径代价；路径少于两个点时返回 -1。 |

### `SkillModifiers`

```csharp
public readonly struct SkillModifiers
```

技能修饰器：已拥有技能的效果合计。各项独立累加，开关项取逻辑或。

| 成员 | 说明 |
|---|---|
| `static SkillModifiers None { get; }` | 没有任何技能。 |
| `int GrowBonusBp { get; init; }` | 生长速度加成（万分比）。 |
| `int YieldFlat { get; init; }` | 每次收获额外单位数。 |
| `int YieldBonusBp { get; init; }` | 收获产量加成（万分比）。 |
| `int SellBonusBp { get; init; }` | 售价加成（万分比）。 |
| `int WaterWindowBonusBp { get; init; }` | 浇水窗口时长加成（万分比）。 |
| `bool AutoWater { get; init; }` | 是否自动浇水。 |
| `bool AutoHarvest { get; init; }` | 是否自动收获。 |
| `int ExtraPlots { get; init; }` | 额外开垦的地块数。 |

## 内容加载

### `IContent`

```csharp
public interface IContent
```

本局使用的全部内容：基础内容、mod 新增内容与补丁合并后的最终结果。
内容在加载后不可变；运行期不增删行，句柄因此在一局内稳定。

每张表按 id 序数排序，句柄 = 下标。带 `Def` 后缀的单例对象来自单个 JSON 文件。
文件名见 [`ContentFiles`](content.md#contentfiles)；字段语义与 JSON 键名见 `docs/06-数据格式.md` 与
`docs/reference/content.md`。

除 [`IContent.WeatherWeeks`](api.md#icontent) 外，每张表都有字符串 id；引用一律用句柄，跨表引用在加载期解析成句柄。

| 成员 | 说明 |
|---|---|
| `int SchemaVersion { get; }` | 内容格式版本。 |
| `ContentFingerprint Fingerprint { get; }` | 内容指纹（全部表 id 的整体哈希）。 |
| `TimeDef Time { get; }` | 时间与日历参数（[`ContentFiles.Time`](content.md#contentfiles)）。 |
| `CalendarDef Calendar { get; }` | 季节与小时天气表（[`ContentFiles.Calendar`](content.md#contentfiles)）。 |
| `ConstantsDef Constants { get; }` | 全局常量（[`ContentFiles.Constants`](content.md#contentfiles)）。 |
| `TuningDef Tuning { get; }` | 调参常量（[`ContentFiles.Tuning`](content.md#contentfiles)）。 |
| `MapDef Map { get; }` | 地图布局（[`ContentFiles.Map`](content.md#contentfiles)）。 |
| `NewGameDef NewGame { get; }` | 新档配置（[`ContentFiles.NewGame`](content.md#contentfiles)）。 |
| `TourismDef Tourism { get; }` | 观光参数（[`ContentFiles.Tourism`](content.md#contentfiles)）。 |
| `SkillShopDef SkillShop { get; }` | 技能商店配置（[`ContentFiles.SkillShop`](content.md#contentfiles)）。 |
| `IContentTable<CropDef> Crops { get; }` | 作物（[`ContentFiles.Crops`](content.md#contentfiles)）。 |
| `IContentTable<SkillDef> Skills { get; }` | 技能（[`ContentFiles.Skills`](content.md#contentfiles)）。 |
| `IContentTable<WeatherDef> Weathers { get; }` | 天气（[`ContentFiles.Weathers`](content.md#contentfiles)）。 |
| `IContentTable<BuildingDef> Buildings { get; }` | 建筑（[`ContentFiles.Buildings`](content.md#contentfiles)）。 |
| `IContentTable<CombinationDef> Combinations { get; }` | 建筑组合（[`ContentFiles.Combinations`](content.md#contentfiles)）。 |
| `IContentTable<CombinationRecipeDef> CombinationRecipes { get; }` | 组合配方（[`ContentFiles.CombinationRecipes`](content.md#contentfiles)）。 |
| `IContentTable<FactoryRecipeDef> FactoryRecipes { get; }` | 加工配方（[`ContentFiles.FactoryRecipes`](content.md#contentfiles)）。 |
| `IContentTable<WorkerDef> Workers { get; }` | 工人模板（[`ContentFiles.Workers`](content.md#contentfiles)）。 |
| `IContentTable<EquipmentDef> Equipment { get; }` | 工人装备（[`ContentFiles.Equipment`](content.md#contentfiles)）。 |
| `IContentTable<ItemDef> Items { get; }` | 道具（[`ContentFiles.Items`](content.md#contentfiles)）。 |
| `IContentTable<LunchDef> Lunches { get; }` | 午饭菜单（[`ContentFiles.Lunches`](content.md#contentfiles)）。 |
| `IContentTable<AnimalDef> Animals { get; }` | 动物（[`ContentFiles.Animals`](content.md#contentfiles)）。 |
| `IContentTable<GatheringNodeDef> GatheringNodes { get; }` | 采集点（[`ContentFiles.Gathering`](content.md#contentfiles)）。 |
| `IContentTable<LandParcelDef> LandParcels { get; }` | 待售土地（[`ContentFiles.Land`](content.md#contentfiles)）。 |
| `IContentTable<VehicleDef> Vehicles { get; }` | 车辆（[`ContentFiles.Vehicles`](content.md#contentfiles)）。 |
| `IContentTable<LicenseDef> Licenses { get; }` | 执照（[`ContentFiles.Licenses`](content.md#contentfiles)）。 |
| `IContentTable<ResearchDef> Research { get; }` | 研究（[`ContentFiles.Research`](content.md#contentfiles)）。 |
| `IContentTable<RequestDef> Requests { get; }` | 委托（[`ContentFiles.Requests`](content.md#contentfiles)）。 |
| `IContentTable<CustomerDef> Customers { get; }` | 顾客（[`ContentFiles.Customers`](content.md#contentfiles)）。 |
| `IContentTable<RivalDef> Rivals { get; }` | 排名对手（[`ContentFiles.Rivals`](content.md#contentfiles)）。 |
| `IContentTable<ContestDef> Contests { get; }` | 评鉴（[`ContentFiles.Contests`](content.md#contentfiles)）。 |
| `IContentTable<RankingFarmDef> RankingFarms { get; }` | 农场榜（[`ContentFiles.RankingFarms`](content.md#contentfiles)）。 |
| `IContentTable<RankingCropDef> RankingCrops { get; }` | 作物产量榜（[`ContentFiles.RankingCrops`](content.md#contentfiles)）。 |
| `IContentTable<PestDef> Pests { get; }` | 害虫（[`ContentFiles.Pests`](content.md#contentfiles)）。 |
| `IContentTable<EventDef> Events { get; }` | 月度事件（[`ContentFiles.Events`](content.md#contentfiles)）。 |
| `IContentTable<StoryDef> Stories { get; }` | 剧情（[`ContentFiles.Stories`](content.md#contentfiles)）。 |
| `IContentTable<DelayedEventDef> DelayedEvents { get; }` | 延迟事件（[`ContentFiles.DelayedEvents`](content.md#contentfiles)）。 |
| `IContentTable<EventLogDef> EventLogs { get; }` | 事件日志模板（[`ContentFiles.EventLog`](content.md#contentfiles)）。 |
| `IContentTable<BibleDef> Bibles { get; }` | 图鉴条目（[`ContentFiles.Bibles`](content.md#contentfiles)）。 |
| `IContentTable<InvestmentDef> Investments { get; }` | 投资（[`ContentFiles.Investments`](content.md#contentfiles)）。 |
| `IContentTable<PlaceDef> Places { get; }` | 场所（[`ContentFiles.Places`](content.md#contentfiles)）。 |
| `IContentTable<TourDef> Tours { get; }` | 观光点（[`ContentFiles.Tours`](content.md#contentfiles)）。 |
| `IContentTable<CharacterDef> Characters { get; }` | 角色（[`ContentFiles.Characters`](content.md#contentfiles)）。 |
| `IContentTable<ChipModelDef> ChipModels { get; }` | 建筑模型（[`ContentFiles.ChipModels`](content.md#contentfiles)）。 |
| `IContentTable<ChipItemDef> ChipItems { get; }` | 建筑内置物件（[`ContentFiles.ChipItems`](content.md#contentfiles)）。 |
| `IReadOnlyList<WeatherWeekDef> WeatherWeeks { get; }` | 天气硬表（[`ContentFiles.WeatherWeeks`](content.md#contentfiles)），按「月 × 周」查。 |
| `IReadOnlyList<ModInfo> Mods { get; }` | 已加载的 mod（按加载顺序）。 |
| `IReadOnlyList<ModComponentSchema> ModComponents { get; }` | mod 动态组件 schema（按 id 排序）。 |
| `IReadOnlyList<ModBlueprintDef> ModBlueprints { get; }` | mod 蓝图（按 id 排序）。 |
| `IReadOnlyList<ModSystemInfo> ModSystems { get; }` | mod 声明式系统（按执行顺序排序）。 |
| `bool TryGetWeatherWeek(int month, int week, out WeatherWeekDef? definition)` | 查某月某周的天气硬表；没有配置时返回 false。 |

### `IContentTable<T>`

```csharp
public interface IContentTable<T>
```

一张内容表。句柄 = 表内按 id 序数排序后的下标；同一份内容在任何机器上句柄都相同。

| 成员 | 说明 |
|---|---|
| `int Count { get; }` | 行数。 |
| `T this[int handle]` | 按句柄取行；越界抛 `ArgumentOutOfRangeException`。 |
| `bool Contains(int handle)` | 句柄是否在表内。 |
| `bool TryGetHandle(string id, out int handle)` | 按 id 查句柄；找不到时 handle 为 -1。id 比较区分大小写。 |
| `bool TryGet(string id, out T definition, out int handle)` | 按 id 查行与句柄；找不到时 definition 为 null、handle 为 -1。 |

### `ContentLoadOptions`

```csharp
public sealed class ContentLoadOptions
```

加载内容的参数。

| 成员 | 说明 |
|---|---|
| `ContentLoadOptions(string dataRoot, string? modsRoot = null)` | 构造参数。 |
| `string DataRoot { get; }` | 基础内容根目录（含 `constants.json`、`crops.json` 等）。 |
| `string? ModsRoot { get; }` | mod 根目录；为 null 或目录不存在时不加载任何 mod。 |

### `ContentLoadResult`

```csharp
public sealed class ContentLoadResult
```

内容加载结果。

| 成员 | 说明 |
|---|---|
| `ContentLoadResult(IContent? content, IReadOnlyList<ContentIssue> issues, IReadOnlyList<string> modLog)` | 构造结果。 |
| `IContent? Content { get; }` | 加载成功时的内容；失败时为 null。 |
| `bool IsSuccess { get; }` | 是否加载成功。 |
| `IReadOnlyList<ContentIssue> Issues { get; }` | 导致加载失败的问题列表（成功时为空）。 |
| `IReadOnlyList<string> ModLog { get; }` | mod 扫描、隔离与合并的日志（按发生顺序）。 |

### `ContentIssue`

```csharp
public sealed record ContentIssue(string Source, string Code, string Message);
```

一条内容问题。基础内容的问题会让加载失败；mod 的问题只记入日志。

| 字段 | 类型 | 说明 |
|---|---|---|
| `Source` | `string` | 问题来源：文件路径、mod id 或表名。 |
| `Code` | `string` | 稳定的机器可读代码（`missing_file`、`invalid_json`、`invalid_value`、`duplicate_id`、`unresolved_reference` 等）。 |
| `Message` | `string` | 面向开发者的诊断文本，不面向玩家。 |

### `ContentFingerprint`

文件：`—`

```csharp
public readonly struct ContentFingerprint
```

内容指纹：全部内容表 id 与内容格式版本的整体哈希，用于判断存档与内容是否配套。

| 成员 | 说明 |
|---|---|
| `ContentFingerprint(ulong hash, int tableCount, int rowCount)` | 构造指纹。 |
| `ulong Hash { get; }` | 全部表 id 依序拼接后的 FNV-1a 64 哈希。 |
| `int TableCount { get; }` | 参与指纹的表数量。 |
| `int RowCount { get; }` | 参与指纹的行总数。 |
