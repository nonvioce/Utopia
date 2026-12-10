# 03 SimHost 桥接与帧序

## 1. SimHost 是什么

`SimHost` 是表现层里**唯一**持有 `ISimulation` 的节点。它负责：

1. 按契约帧序调用 `Update` / `Step` / `Execute` / `Validate` / `DrainEvents`。
2. 把 `ISimEvent` 翻译成 Godot 信号（表见 `02-信号契约.md`）。
3. 读取单例状态（钱包、日期、速度、暂停）并缓存，变化时才发信号。
4. 把 `CommandError` 翻译成玩家可读文案（文案属于表现层，不属于模拟层）。

它**不**做：规则计算、按钮可用性判定（调用 `Validate`）、世界实体遍历。

## 2. 每帧顺序（严格按契约 02）

```text
_Process(delta):
  1. 若未绑定 / 未在实时模式 → return
  2. if (!paused) sim.Update(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
  3. DrainEvents() → 按 Seq 顺序翻译为信号
  4. 读 Wallet / Date / Speed / IsPaused → 变化则发对应信号
  5. EmitSignal(Ticked, sim.Tick)
```

命令由 UI/输入事件在**帧间**触发，顺序是：

```text
Validate(command) → 失败：CommandRejected 信号，结束
                  → 成功：Execute(command) → DrainEvents() → 翻译信号
```

命令立即生效；`Execute` 产生的事件在同一帧的 `DrainEvents` 里取到（契约 03 §1）。
`Ticked` 始终在 `DrainEvents` 之后发，保证视图看到的是稳定状态。

## 3. 两种推进模式

| 模式 | 触发 | 用途 |
|---|---|---|
| 实时模式 | `_Process` 调 `Update(nowMs)` | 正常游戏 / 桌面运行 |
| 固定步模式 | `StepTicks(n)` 调 `sim.Step(n)` | headless 自测、回放、调试快进 |

头部 smoke 参数：`godot --headless --path game -- --smoke` 时 `Main` 使用固定步模式，一次 `StepTicks(600)`，不等待真实时间。

## 4. 事件 → 信号映射

| `ISimEvent` | Godot 信号 |
|---|---|
| `DayStarted` | `DayStarted` |
| `SpeedChanged` | `SpeedChanged` |
| `CropPlanted` | `CropPlanted` |
| `CropStageAdvanced` | `CropStageAdvanced` |
| `CropMatured` | `CropMatured` |
| `CropWatered` | `CropWatered` |
| `CropHarvested` | `CropHarvested`（并 `Notice` 收入） |
| `CropDied` | `CropDied` |
| `WeatherChanged` | `WeatherChanged` |
| `DisasterStarted` | `Notice`（灾害提示） |
| `OfflineSettled` | `Notice`（挂机结算提示） |
| `ClockRolledBack` | `Notice`（时钟回拨提示） |
| 其他 | 本批忽略；不建兜底总线 |

忽略事件不等于丢状态：需要状态时读 `World` / `Rules`。

## 5. 暂停与加速

- 暂停：`sim.SetPaused(bool)`，成功后发 `PausedChanged`；暂停时不调 `Update`（契约保证暂停只前移锚点）。
- 加速：`sim.Execute(new SetSpeed(speed))`，合法性先 `Validate`；成功事件 `SpeedChanged` 驱动 UI。
- 速度档位从 `sim.Content.Time.SpeedMultipliers` 读取，不在表现层硬编码 1/2/4。

## 6. dev / prod 切换

```csharp
// App/SimulationBootstrap.cs
#if DEBUG
    // 假模拟器：仅 Debug 引用 game/dev 工程
    ISimulationFactory factory = new DevSimulationFactory();
    ContentLoadResult content = factory.LoadContent(new ContentLoadOptions("dev://builtin"));
#else
    // 正式实现交付后改为：
    // ISimulationFactory factory = new Funfun.Sim.SimulationFactory();
    // ContentLoadResult content = factory.LoadContent(new ContentLoadOptions(dataRoot, modsRoot));
    throw new NotSupportedException("正式模拟层 Funfun.Sim 尚未交付；Release 构建不注入假数据。");
#endif
```

- dev 工程只在 `Debug` 配置被主工程 `ProjectReference` 引用，生产场景不含 dev 节点。
- `Main` 在 Release 下捕获异常，显示只读错误面板并退出，不静默使用假数据。

## 7. 命令门面

`SimHost` 暴露少量语义方法，不让 UI 直接拼命令：

| 方法 | 命令 | 说明 |
|---|---|---|
| `TryPlant(plot, cropId)` | `PlantCrop` | 先 `Validate`，失败发 `CommandRejected` |
| `TryWater(plot)` | `WaterPlot` | 同上 |
| `TryHarvest(plot)` | `HarvestPlot` | 同上 |
| `TrySell(cropId, units)` | `SellCrop` | 同上 |
| `RequestSpeed(speed)` | `SetSpeed` | 同上 |
| `SetPaused(bool)` | `SetPaused` | 直接调用 |

按钮可用性：UI 调 `SimHost.CanPlant/CanWater/CanHarvest`，内部只做 `sim.Validate(...)`，不自己判断。

## 8. 文案映射

`CommandError` → 中文提示的映射放在 `Sim/CommandErrorText.cs`，属于表现层；模拟层不产出玩家文案（契约 03 §2）。

示例：

| `CommandError` | 文案 |
|---|---|
| `PlotOccupied` | 这块地已经有作物了 |
| `CropNotMature` | 还没成熟，再等等 |
| `InsufficientGold` | 金币不够 |
| `NotAPlot` | 这不是可耕种的地块 |
| 其他 | 操作失败（错误码 N） |
