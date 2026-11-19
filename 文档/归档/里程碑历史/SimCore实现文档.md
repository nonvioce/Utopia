# SimCore 实现文档

> **M1 已实现（2026-10-24）**：本文主体仍是 M0 基线；存档 schema v2、全量实体/store、状态 tick_effects、天气/疾病、装备来源回滚、建造材料原子消耗、AI 分桶修复等 M1 变更以 **`M1实现文档.md` 为准**。当前测试：SimCore 138 通过 / 1 跳过，覆盖率 83.84%（Mech 93.62%）。

- 版本：v1.1（M0 快照，2026-10-23；M1 增量见 `M1实现文档.md`）
- 状态：已完成；115 个测试通过 / 1 个跳过（M0 快照），全量稳定；总行覆盖率 75.72%、Mech 93.07%（CI 门禁 70% / 90%）
- 代码位置：`Y:\Utopia\src\SimCore`（56 个 .cs 文件，约 18,000 行，全中文注释）
- 测试位置：`Y:\Utopia\tests\SimCore.Tests`（M0：115 通过 / 1 跳过；M1：138 通过 / 1 跳过；含确定性回归夹具）
- 数据位置：`Y:\Utopia\data`（18 类 JSON 数据表）
- 上游文档：`游戏架构设计v0.2.md`（内容版本 v0.3）、`技术设计/01-08`
- 定位：本文是**M0 代码的权威说明**；M1 变更以 `M1实现文档.md` 为准。与设计文档不一致处列在 §13。

---

## 目录

1. [文档定位与阅读路径](#1-文档定位与阅读路径)
2. [快速开始](#2-快速开始)
3. [架构总览](#3-架构总览)
4. [主循环与确定性](#4-主循环与确定性)
5. [基础设施（Infra）](#5-基础设施infra)
6. [ECS 存储](#6-ecs-存储)
7. [机制模块（Mech）](#7-机制模块mech)
8. [域模块（Domain）](#8-域模块domain)
9. [内容数据表](#9-内容数据表)
10. [事件与命令速查](#10-事件与命令速查)
11. [组件与属性键速查](#11-组件与属性键速查)
12. [存档系统](#12-存档系统)
13. [已知限制与实现偏差](#13-已知限制与实现偏差)
14. [扩展指南](#14-扩展指南)
15. [测试与验收](#15-测试与验收)
16. [附录：文件索引](#16-附录文件索引)

---

## 1. 文档定位与阅读路径

SimCore 是**纯 C#、零 Godot 依赖、确定性 30Hz** 的模拟层。表现层（GDScript 表现层 + C# SimHost 桥）与它只有三个边界：

| 边界 | 通道 | 载体 |
|---|---|---|
| 命令进 | C1 | `SimCommand`（意图，入队不校验） |
| 状态出 | C2 | `SimSnapshot`（每 tick 末产出的 SoA 数组） |
| 事实出 | C3 | `SimEvent` 广播（可按类型订阅） |

其余一切（同 tick 内域间协作、机制模块调用、存档）都在 SimCore 内部完成，外部不可见。

**建议阅读路径**

- 想跑起来：§2 → §9
- 想改玩法：§8（找到域）→ §9（加数据）→ §14
- 想加系统：§3、§4 → §7/§8 → §14
- 排查数值/确定性：§4.3 → §5

---

## 2. 快速开始

### 2.1 构建与测试

```bash
cd Y:\Utopia
dotnet build src/SimCore/SimCore.csproj
dotnet test  tests/SimCore.Tests/SimCore.Tests.csproj
```

### 2.2 最小可运行示例

```csharp
using SimCore.Infra;
using SimCore.World;

// 1. 创建引擎:加载 data/ + 校验 + 装配 13 个域模块
//    saveRoot 省略时默认 <dataDir>/../saves(即 Y:\Utopia\saves)
var engine = SimEngine.Create(@"Y:\Utopia\data", worldSeed: 12345);

// 2. 开档:玩家(human/warrior)+ 测试怪物(goblin)+ 默认城镇 + 100 金币
engine.StartNewGame(new Cell(0, 0), new Cell(1, 0));

// 3. 发命令(表现层/AI 共用 C1;非法命令由域模块丢弃,不崩溃)
engine.EnqueueCommand(new SimCommand(CommandIds.MoveTo, engine.Player, 5, 0));
engine.EnqueueCommand(new SimCommand(CommandIds.BasicAttack, engine.Player, (int)engine.Monster.Value, 0));

// 4. 推进模拟(30Hz;渲染层按累加器每 2 帧调一次)
for (int i = 0; i < 300; i++)
{
    engine.Tick();

    // 5. 每 tick 末读快照(实体数、位置、血量…)
    SimSnapshot snap = engine.Snapshot;
    for (int e = 0; e < snap.Count; e++)
    {
        int id = snap.Ids[e];
        int x = snap.Pos[e * 2], y = snap.Pos[e * 2 + 1];
        int hpRaw = snap.HpMp[e * 2], mpRaw = snap.HpMp[e * 2 + 1];
    }
}

// 6. 存档(槽位 1-5)
engine.SaveGame(1);
engine.LoadGame(1);
```

### 2.3 订阅事实事件

```csharp
engine.Bus.Subscribe(EventIds.Kill, (in SimEvent ev) =>
{
    // 施动者型事件:Target=0,Source=击杀者;载荷 = KillInfoPayload
    var kill = engine.Arena.GetRef<SimCore.Domain.CombatCore.KillInfoPayload>(ev.Payload);
});

engine.Bus.Subscribe(EventIds.KnowledgeUnlocked, (in SimEvent ev) =>
{
    var info = engine.Arena.GetRef<SimCore.Domain.ItemCore.KnowledgeInfoPayload>(ev.Payload);
    // info.KnowledgeId / info.Source(0 书 / 1 导师 / 2 任务 / 3 熟练度 / 4 融合)
});
```

> **载荷生命周期**：`SimEvent.Payload` 是 `TickArena` 句柄，**只在当前 tick 内有效**（每 tick 开始 `Arena.Reset()`）。跨 tick 必须拷贝。

### 2.4 M0 表现层桥接 API（2026-10-23 新增）

为 `Game.dll`/`SimViewBridge`（现行桥 `src/Bridge/SimHost.cs`）补充的**只读查询**与**系统动作**（不改变模拟规则）：

```csharp
// 只读查询(表现层 HUD/实体视图)
IEntityQuery engine.Entities;                 // GetMaxHp/GetStat/RaceOf/HpPct/IsAlive…
IItemQuery   engine.Items;                    // Count/GetEquipped/CopyInventory(新增)
int n = engine.Items.CopyInventory(owner, Span<ItemStackView> buffer); // 按 slot 升序

// 区块编辑掩码只读(硬边渲染)
ushort WorldCore.GetOverride(Cell c);          // 0 = 无覆盖
bool WorldCore.TryGetOverride(Cell c, out ushort blockId); // 区分 Air(0) 覆盖

// 系统动作(主循环之外调用;表现层开档/刷怪/发物资)
EntityId engine.SpawnMonster(Cell cell);       // 哥布林 + 掉落表 + AI + 超时回收
bool engine.GrantItem(EntityId to, ushort itemId, int count); // 走 0x160
```

`SimCommand(CommandIds.Gather, ...)` 的 `Payload` 传工具物品句柄（0 = 徒手）。

---

## 3. 架构总览

### 3.1 分层与依赖规则

```
┌────────────────────────────────────────────────────────────┐
│ SimEngine（组合根 + 主循环）                                 │
├────────────────────────────────────────────────────────────┤
│ Domain（13 个域模块：持有游戏状态，做编排）                    │
│   WorldCore EntityCore CombatCore ItemCore SurvivalCore     │
│   GatheringCore FarmCore BreedCore EconomyCore MoralityCore │
│   AICore AutoCore QuestCore                                 │
├────────────────────────────────────────────────────────────┤
│ Mech（14 个文件 / 16 个概念模块：无状态小工具，接口注入组合）    │
│   GridMath TimerSystem StatusEffectStack DamagePipeline     │
│   GeneticsEngine EffectPrimitives TriggerDispatcher         │
│   GrowthCurves PricingModel KnowledgeGate LootTable         │
│   Pathfinding MutationTable NetworkGraph                    │
│   （RngStream、Calendar 位于 Infra，概念上同属机制层）         │
├────────────────────────────────────────────────────────────┤
│ Infra（Fp32 RngStream Clock/Calendar TickArena EventBus     │
│        SimEvent SimCommand EntityId SimLog Geometry）        │
│ + Components（中立组件结构体） + Content（数据表与契约）        │
│ + World（ECS 存储） + Save（存档）                            │
└────────────────────────────────────────────────────────────┘
```

**依赖纪律（人工审查 + 待 CI analyzer 强制）**

| 规则 | 说明 |
|---|---|
| `SimCore` 零 Godot 引用 | 纯 net8.0，可无头运行、可整体搬服务器 |
| `Mech` 不得引用 `SimCore.Domain.*` | 机制模块只依赖 `Infra` / `Components` / `Content` |
| `Domain.*` 之间不得互相引用 | 域间协作只走事件总线；跨域共用载荷放 `Infra/EventPayloads.cs` |
| 无 `float` / `double` | 一切分数走 `Fp32`；违者请在审查中拦截（analyzer 尚未配置） |
| 无 `System.Random` / `DateTime` | 随机一律 `RngStream`；时间一律 tick |

> 跨域类型互引的实际处理：`GatherPayload` / `GatherResultPayload` / `ActReportPayload` 等**跨域载荷**放在 `Infra/EventPayloads.cs`；各域专属载荷放在各自 `Events.cs`。

### 3.2 目录树

```
src/SimCore/
  Infra/
    Fp32.cs            Q16.16 定点数
    RngStream.cs       xorshift128+ 随机流 + RngSalts 盐表
    Clock.cs           时钟常量、Calendar 历法、天气矩阵
    TickArena.cs       tick 级载荷暂存区
    EventBus.cs        事件总线 + IEventBus
    SimEvent.cs        SimEvent / EventIds / SimCommand / CommandIds
    EventPayloads.cs   跨域共用载荷（含 ActReportPayload/ActTypes）
    EntityId.cs        24bit index + 8bit generation
    Geometry.cs        Cell / ChunkPos（32×32 区块）
    SimException.cs / SimLog.cs
  Components/
    Components.cs      24 个组件 + 内联数组缓冲 + StatKey
  Content/
    ContentContracts.cs  枚举 + DTO + IContent 契约
    ContentDB.cs         加载/句柄分配/解析/索引/校验
    Validator.cs         跨表语义校验
  Mech/                14 个机制模块文件（见 §7）
  Domain/              13 个域模块（见 §8）
  World/
    Archetype.cs       archetype-lite 列存储
    IWorld.cs          ECS 世界接口
    World.cs           ECS 实现
    SimContext.cs      预留的 tick 上下文（当前未接线，见 §13）
    SimEngine.cs       组合根 + 主循环 + 快照 + 命令路由
  Save/
    SaveSystem.cs      存档调度 + ISaveBackend + JsonFileBackend + RegionCodec
```

### 3.3 装配顺序（`SimEngine.Create`）

1. `ContentDB.Load(dataDir)` → 校验；有任何错误 → 抛 `SimException` 并列出全部错误（**拒绝启动**）
2. 基础设施：`World` / `EventBus` / `TickArena`
3. 机制模块：`EffectRegistry` / `TriggerDispatcher` / `RequestSink`
4. archetype 注册：
   - 角色 archetype = Position + Movement + Stats + StatBlock + Passives + Statuses + Timers + Skills + **Needs + Morality**（v0.3 后所有角色带生存与道德组件）
   - 投射物 archetype = Projectile + Position
5. 域模块（固定顺序构造，依赖经构造函数注入读接口）
6. 存档系统 + 域存档源注册
7. 请求处理器注册（`SubscribeDirected`，一个事件类型只能绑定一个所有者）
8. 事实订阅注册（域间协作 + TriggerDispatcher 触发点）
9. 返回引擎；调用方 `StartNewGame` 才算开档

**域构造依赖图（关键边）**

```
WorldCore ← 无域依赖
EntityCore ← WorldCore(IWorldQuery)
CombatCore ← EntityCore
ItemCore ← EntityCore
SurvivalCore ← WorldCore, EntityCore, ItemCore
GatheringCore ← WorldCore, EntityCore, ItemCore
FarmCore ← WorldCore, EntityCore, ItemCore
BreedCore ← EntityCore, ItemCore
EconomyCore ← EntityCore, ItemCore
MoralityCore ← EntityCore
AICore ← EntityCore, WorldCore, CombatCore（直接调 C1 路由辅助）
AutoCore ← EntityCore, ItemCore, WorldCore
QuestCore ← EntityCore
```

> AICore 直接持有 `CombatCore` / `WorldCore` 是为了复用其**命令路由辅助**（`OnBasicAttackCommand` / `OnMoveTo`），不经事件——这是当前唯一的跨域直调例外，后续可改为发布 `SquadOrderRequest` 等事件。

---

## 4. 主循环与确定性

### 4.1 每 tick 的固定顺序（顺序即 ABI）

```
SimEngine.Tick()
  0. Arena.Reset(); 各域 BeginTick(tick)
  1. 消费 C1 命令（DrainCommands → 域路由辅助 → 发布请求事件）
  2. WorldCore.Tick()       顺位 1  区块加载 → 移动 → 日历 → 野生回收
  3. SurvivalCore.Tick()    顺位 2  饥饿/口渴/体温/触底伤害
  4. GatheringCore.Tick()   顺位 3  采集物再生
  5. AICore.Tick()          顺位 4  效用决策（分桶节流）
  6. CombatCore.Tick()      顺位 5  投射物 → 平 A
  7. FarmCore.Tick()        顺位 6  作物生长（每 10 tick）
  8. BreedCore.Tick()       顺位 7  孵化/驯服度
  9. AutoCore.Tick()        顺位 8  机器加工（每 10 tick）
 10. EconomyCore.Tick()     顺位 9  撮合/物价（每 10 tick）
 11. MoralityCore.Tick()    顺位 10 道德衰减（每游戏日）
 12. QuestCore.Tick()       顺位 11 保留槽位（事件驱动即时结算）
 13. TriggerDispatcher.PeriodicScan()   on_tick / on_move 周期型被动（K=10）
 14. Publish(TickEnd 0x001)  EntityCore 收敛回收 + ItemCore 合成到期
 15. BuildSnapshot()         C2 快照
```

> **新系统只能追加到所在域的固定位置**；改动顺序必须重跑确定性回归（目前为人工，CI 待建）。

### 4.2 三种交互形态

| 形态 | 机制 | 例子 |
|---|---|---|
| 请求（C5） | `SubscribeDirected` 静态绑定唯一所有者；发布点**同步结算** | 0x100 伤害 → EntityCore；0x160 转移 → ItemCore |
| 事实（C6） | `Subscribe` 广播，按注册顺序派发；TriggerDispatcher 也在订阅者中 | 0x108 受伤 → 被动；0x1C8 采集 → 任务 |
| 查询（C4） | 域读接口经构造函数注入，只读、无副作用 | `IEntityQuery.GetStat` / `IItemQuery.Count` |

**递归守卫**：`EventBus.Depth > 3` 时丢弃事件 + 记日志（被动级联防护）。

### 4.3 确定性纪律（必须遵守）

1. **禁浮点**：所有分数用 `Fp32`；整数计数用 `int`/`long`。
2. **随机只来自 `RngStream`**：按用途盐 Fork，实体级流经 `IEntityQuery.RngOf(id, salt)` 缓存。
3. **禁止无序遍历**：迭代顺序只能来自 archetype 行序、数组行序、`plotId`/`machineId` 等**升序排序**、ContentDB 句柄序。代码中出现的 `Dictionary` 遍历都必须先复制键再**排序**（例：FarmCore 地块、AutoCore 机器、RegionCodec 输出）。
4. **tick 内同步**：发布即派发，不允许延迟到 tick 末（TickEnd 除外，它是明确的收敛点）。
5. **Arena 载荷不跨 tick**。

**已知的确定性小坑**

- `World.QueryInto` 返回**存活**实体（despawn 排队行不计）；`World.Count` 已对齐同一口径（v1.0 修复，否则快照缓冲会越界）。
- `Fp32` 量程 ±32767.999：像 `36000*3` 这样的常量不能走 `Fp32.FromInt`，必须用 `Fp32.FromRatio(1, 108000)`（生存衰减已修正）。
- `Archetype` 的静态列工厂缓存已加锁（并行装配/测试安全）。

---

## 5. 基础设施（Infra）

### 5.1 Fp32（Q16.16）

```csharp
public readonly struct Fp32 {
    public readonly int Raw;
    public const int OneRaw = 1 << 16;          // 65536
    public static Fp32 FromInt(int v);
    public static Fp32 FromRatio(int num, int den);  // 长除,分母可超量程
    public static Fp32 FromDecimal(decimal v);
    public static Fp32 Parse(string text);      // 数据表字符串小数
    public static Fp32 One/Zero;
    public static Fp32 Clamp(Fp32 v, Fp32 min, Fp32 max);
    public static Fp32 Min/Max/Abs;
    public int ToIntRounded();                  // RoundHalfUp
    public int ToIntFloor();                    // 算术右移
}
```

- 乘除一律 `checked` + RoundHalfUp；溢出抛 `SimException`。
- 序列化存 `Raw`（JSON 中为 int）。
- **量程提醒**：绝对值 ≤ 32767.999；超量程常量请在内容表用字符串小数或拆分计算。

### 5.2 RngStream（xorshift128+）

```csharp
public struct RngStream {
    public static RngStream Create(ulong seed);              // SplitMix64 暖机
    public static RngStream FromState(ulong s0, ulong s1);
    public RngStream Fork(ulong salt);                       // 派生子流,父流不变
    public ulong NextU64(); public uint NextU32();
    public int NextInt(int minInclusive, int maxExclusive);  // 拒绝采样
    public bool NextChance(int num, int den);
    public int NextWeighted(ReadOnlySpan<int> weights);
    public (ulong s0, ulong s1) State { get; }
}
```

**用途盐表 `RngSalts`**（改盐 = 破坏既有存档的随机序列）

| 盐 | 用途 |
|---|---|
| `Crit` | 暴击判定（CombatCore） |
| `Loot` | 击杀掉落 |
| `Genetics` | 遗传重组 |
| `Mutation` | 变异抽取 |
| `Passive` | 被动概率 |
| `Ai` | AI 打破同分 |
| `Tame` | 抓捕/逃逸 |
| `Pest` | 虫害 |
| `Weather` | 天气转移 |
| `GatherLoot` | 采集产出（v0.3） |
| `Breed` | 繁殖重组（v0.3） |
| `Escape` | 逃逸判定（v0.3） |

实体级随机流：

```csharp
ref RngStream rng = ref entityQuery.RngOf(entityId, RngSalts.GatherLoot);
// 首次 = RngStream.Create(worldSeed).Fork(id.Value ^ salt);之后缓存(每实体 ≤8 条)
```

### 5.3 时钟与历法（Clock.cs）

| 常量 | 值 |
|---|---|
| `SimClock.TicksPerSecond` | 30 |
| `SimClock.TicksPerDay` | 36000（=20 现实分钟） |
| `SimClock.SeasonLenDays` | 10 |
| 相位 | 黎明 [0,6000) / 白天 [6000,21000) / 黄昏 [21000,24000) / 夜晚 [24000,36000) |

`Calendar` API：`DayOfTick` / `TickOfDay` / `SeasonOfTick` / `PhaseOfTick` / `IsNight` / `TemperatureBaseline(season, climate)` / `HumidityBaseline` / `RollWeather` / `Advance`。

- 气候编码 `climate = (温度带 << 4) | 湿度档`（带：0 寒 / 1 温 / 2 热；档：0 干 / 1 中 / 2 湿）。
- 天气 4 态（晴/雨/雪/风暴），马尔可夫矩阵内置默认表；低温雨→雪。

### 5.4 TickArena

```csharp
uint h = arena.Alloc(payload);          // 精确结构体
uint h = arena.AllocBytes(bytes);       // 变长字节(带长度前缀)
uint h = arena.AllocString(text);
ref T p = ref arena.GetRef<T>(h);
ReadOnlySpan<byte> b = arena.GetBytes(h);
```

- 每 tick 开始 `Reset()`（游标归零，不逐条释放）。
- **变长数据（基因组、路径）不要塞进载荷结构体**——会导致 `unmanaged` 约束失败。当前做法：基因组经 `correlationRef` 挂接（BreedCore），路径走域内表。

### 5.5 EventBus / SimEvent

```csharp
bus.Subscribe(ushort type, SimEventHandler h);              // 广播订阅
bus.SubscribeDirected(ushort type, SimEventHandler h);      // 请求处理器(每类型唯一)
bus.Publish(in SimEvent ev);
int depth = bus.Depth;
```

`SimEvent` 字段：`Type` / `Target` / `Source` / `Value`(Fp32) / `Payload`(arena 句柄) / `Flags`。

- `SimEvent.Directed(...)`：请求（C5），Target = 载荷上下文，非实体数据填 `default`。
- `SimEvent.Broadcast(...)`：事实（C6），施动者型事件（on_hit/on_kill/on_cast）约定 **Target=0、Source=施动者**。
- 事件类型上限 `0x1D0`（含 GatheringCore 段）。

### 5.6 SimCommand 与命令路由

`SimEngine.DrainCommands` 把命令翻译成请求事件。命令表见 §10.2。玩家与 AI 共用。

### 5.7 其他

- `EntityId`：`uint`，低 24 位 index、高 8 位 generation；`IsValid` = 非 0。
- `Cell(int X, int Y)`；`ChunkPos.Size = 32`；负坐标用 `floorDiv`（`Cell.FloorDiv`）。
- `SimLog`：`Debug/Info/Warn/Error` + `Sink` 委托（宿主可接 Godot 日志）+ `Recent(n)`。
- `SimException`：内部不变量破坏；主循环捕获 = 崩溃转储语义。

---

## 6. ECS 存储

### 6.1 Archetype-lite

- `ArchetypeId` = 排序后组件类型名集的 FNV-1a。
- 每个 archetype：SoA 列（每组件一列 `T[]`）+ 实体 ID 数组；`Add/Remove` = 跨 archetype 迁移（swap-remove + append）。
- **遍历顺序** = archetype id 升序 → 行序；禁止按字典序迭代实体集合。

### 6.2 IWorld API

```csharp
EntityId id = world.Spawn(archetypeId);
world.Despawn(id);                 // 置死亡标记,排队
world.ReclaimDespawned();          // tick 末回收(generation++)
bool ok = world.Exists(id);
ref T c = ref world.Get<T>(id);
world.Set(id, in c); world.Add(id, in c); world.Remove<T>(id);
int n = world.Count<A, B>();
int n = world.QueryInto<A, B>(buffer);   // 只返回存活实体
```

> 结构变更（Add/Remove/Spawn）会使已取的 `ref` 失效；只在请求处理器/装配点做结构变更。

### 6.3 组件目录（24 个）

| 组件 | 字段 | 所有者 | 状态 |
|---|---|---|---|
| CompPosition | Cell Cell; byte Facing | WorldCore | 使用 |
| CompMovement | int PathRef; Fp32 Speed, Progress | WorldCore | 使用（Speed 由 MoveSpeed 编译同步） |
| CompStats | Fp32 Hp, Mp; int StatHash; uint ModifierVersion | EntityCore | 使用 |
| CompStatBlock | int BaseHash, AdditiveHash, MultHash | EntityCore | 使用 |
| CompPassives | Buf32<uint> Refs; byte Count | EntityCore | 使用（≤20） |
| CompStatuses | Buf16<StatusEntry>; byte Count | EntityCore | 使用 |
| CompTimers | Buf16<TimerEntry>; byte Count | EntityCore | 使用 |
| CompSkills | Buf4<SkillSlot>; byte Count | CombatCore | 使用 |
| CompInventory | int OwnerRef | ItemCore | 预留（ItemCore 尚未用它挂库存） |
| CompGenome | Buf512<byte> Bytes; ushort Length | BreedCore | 使用（子代挂接） |
| CompTaming | Fp32 Tameness; EntityId Tamer; byte EscapeCooldown | BreedCore | 使用（抓捕时 Add） |
| CompMorality | int Morality; ushort Flags | MoralityCore | 使用（所有角色初始化） |
| CompNeeds | Fp32 Hunger, Thirst, BodyTemp, Disease | SurvivalCore | 使用（所有角色初始化） |
| CompTaskQueue | Buf8<uint>; byte Count | AICore | 使用（任务分配） |
| CompUtility | Buf16<int>; byte Count | AICore | 预留 |
| CompFaction | ushort FactionRef; sbyte Reputation | MoralityCore | 预留 |
| CompCrop | int PlotRef | FarmCore | 预留（地块表按 plotId 索引） |
| CompMachine | uint MachineRef; byte State | AutoCore | 预留（机器表按 machineId 索引） |
| CompNetworkNode | uint NodeRef; ushort NetKind | AutoCore | 预留 |
| CompVision | Buf32<byte>; byte Count | AICore | 预留 |
| CompDespawnRule | ushort RuleRef; ulong DespawnTick | WorldCore | 使用（野生回收） |
| CompAI | ushort BrainRef; byte ScheduleState | AICore | 使用（怪物/测试怪） |
| CompLoot | Buf8<uint> DropTableRefs; byte Count | CombatCore | 使用（击杀掉落） |
| CompProjectile | Cell Origin, Target; Fp32 T; ushort SkillRef | CombatCore | 使用 |

内联缓冲：`Buf4<T>` / `Buf8<T>` / `Buf16<T>` / `Buf32<T>` / `Buf512<T>`（值语义、无对象头、可确定性序列化）。

### 6.4 实体生命周期

- `Spawn` → 装配（EntityCore 0x104）→ 0x10A 广播
- 死亡：0x100 hp≤0 → 0x109 广播 → tick 末 `ReclaimDespawned`（generation++）
- 野生超时：`CompDespawnRule.DespawnTick ≤ tick` → `WorldCore.Tick` 内 `Despawn`
- EntityCore 在 TickEnd 统一回收并清理状态字典（防悬垂）

---

## 7. 机制模块（Mech）

> 规则：无状态优先、不引用 Domain、可独立单测。下表 14 个文件 + `RngStream`/`Calendar`（Infra）= 16 个概念模块。

### 7.1 GridMath

网格纯函数：`Neighbors8/Neighbors4`（固定方向序 N,NE,E,SE,S,SW,W,NW）、`Chebyshev`、`Manhattan`、`LineOfSight`（Bresenham）、`BresenhamLine`、`ToChunk/ChunkOrigin`、`FloodFill`、`DirBetween8`。

### 7.2 TimerSystem

`CompTimers` 上的绝对 tick 定时器：

```csharp
TimerSystem.Set(ref timers, TimerId.Cooldown, nowTick, duration);
bool ready = TimerSystem.IsReady(in timers, id, nowTick);
bool consumed = TimerSystem.Consume(ref timers, id, nowTick);
int n = TimerSystem.TickExpire(ref timers, nowTick, expiredOut);
```

内建 ID：1 Cooldown / 2 BreedCooldown / 3 Tame / 4 DiseaseIncubation / 5 MachineCycle / 6 CropStage / 7 ImmunityWindow / 8 EscapeCooldown；0x0100+ 由内容分配。

### 7.3 StatusEffectStack

`CompStatuses` 上应用/衰减/合并修正：

```csharp
StatusEffectStack.Apply(ref statuses, in def, in args, content);   // 栈规则 refresh/replace/independent
StatusEffectStack.TickDecay(ref statuses, removedOut);
StatusEffectStack.QueryModifiers(in statuses, content, modsOut);
StatusEffectStack.Has(in statuses, statusId);
StatusEffectStack.TotalStacks(in statuses, statusId);
```

- 条目序 = 应用顺序；`RemainingTicks = 0` 表示永久。
- 冲突组：Apply 前移除同组其他状态。

### 7.4 DamagePipeline

纯函数伤害结算：`Resolve(in DamageInput, content) → DamageResult`。
阶段：抗性（物理 `raw×100/(100+armor)`，法术同理）→ 护盾吸收 → 类型乘数 → 吸血/反弹。

### 7.5 EffectPrimitives

25 个数据驱动原语（`EffectPrimitive` 枚举 0-24，含 M0 补充的 `Damage`）。执行器只经 `IRequestSink` 发请求，绝不直改组件。
组合原语：`chance` / `branch` / `target_select` / `condition_compare`（递归，深度受 EventBus 守卫）。

### 7.6 TriggerDispatcher

被动订阅倒排索引：`Rebuild(id, passiveRefs, content)` / `Remove(id)` / `Dispatch(ev, rng, sink, query)` / `PeriodicScan(...)`。

- 16 个触发点；`stat_mod` 静态被动不进索引（由 EntityCore 编译进修饰器栈）。
- `on_tick` / `on_move` 周期型：K=10 分桶扫描。
- 派发主体规则：on_hit/on_kill/on_cast 取 Source，其余取 Target。

### 7.7 GrowthCurves

```csharp
long exp = GrowthCurves.ExpForLevel(level, in params);   // 查预计算表
int level = GrowthCurves.LevelForExp(exp, in params);    // 二分
int tier = GrowthCurves.ProficiencyTier(points, thresholds);
int n = GrowthCurves.DeriveStats(in primary, proficiency, in curve, outStats);
```

经验表由 ContentDB 构建期按 `curves` 表预计算（长整型，避免 Fp32 量程）。

### 7.8 PricingModel

```csharp
Fp32 price = PricingModel.NextPriceTick(in priceParams, stock, demand);
int cmp = PricingModel.CompareOrder(in a, in b);   // 价格(买卖方向) → tick → orderId 全序
bool ok = PricingModel.CanMatch(in bid, in ask);
```

公式：`Base × clamp(1 + K×(demand−stock)/stock, Min, Max)`；`stock ≤ 0` 取 `Base×Max`；`K=0` 恒 Base。

### 7.9 KnowledgeGate（v0.3：五途径）

```csharp
bool can = KnowledgeGate.CanUnlock(knowledgeId, in bits, in state, content);  // 四途径 OR
bool isNew = KnowledgeGate.ApplyUnlock(knowledgeId, ref bits, content);        // 幂等置位
int n = KnowledgeGate.CheckFusion(changedDir, in progress, content, unlocksOut); // 第五途径
```

- 四途径：书本 / 熟练度 / 导师 / 任务（`KnowledgeUnlockPath`）。
- 融合：`knowledge/fusions.json` 双方向阈值；`FusionsWithDir` 按（另一方向, ID）升序返回规则。
- 位集下标 = 知识句柄 − 1。

### 7.10 LootTable

```csharp
int n = LootTable.Roll(ref rng, luck, in table, content, results);
```

- 稀有权重 `weight × (1 + luck)`；数量区间；条件过滤；嵌套表深度 ≤3；输出上限 64。
- v0.3：`luck` 由调用方传击杀者/采集者的 `StatKey.Luck`。

### 7.11 GeneticsEngine

```csharp
bool ok = GeneticsEngine.Validate(genome, in geneTable);
byte[] child = GeneticsEngine.Cross(mother, father, ref rng, materials, in motherTable, in fatherTable);
int n = GeneticsEngine.Phenotype(genome, in geneTable, modsOut);
```

- 基因组：每位点 4 字节 `(locus, allele) × 2`，数组序 = 位点序。
- 显性 0 / 隐性 1 / 共显 2（两等位修正均值合并）。
- 材料影响按权重占比替换；逐位点变异率；跨种族扰动率 `cross_perturb`。

### 7.12 MutationTable

```csharp
ushort id = MutationTable.RollMutation(ref rng, category, in ctx, content);  // 0 = 无(不耗随机)
ushort id = MutationTable.RollHeredity(ref rng, in ctx, content);            // 遗传 → 回退随机表
bool ok = MutationTable.TryGetCure(mutationId, content, out cureItemId);
(int sm, int pr) = MutationTable.Describe(mutationId, content, statMods, passiveRefs);
```

### 7.13 Pathfinding

```csharp
PathResult r = Pathfinding.FindPath(in request, in costMapSnapshot);
```

- 8 方向 A* + 对角剪枝；二叉堆按 (f, node) 全序；步数上限 16384。
- 工作线程安全（只读快照、无 Godot）。
- **当前未被移动系统使用**（移动仍是 Bresenham 直线）。

### 7.14 NetworkGraph

```csharp
int components = NetworkGraph.RebuildComponents(in graph, in changes, componentOf);
int iters = NetworkGraph.AdvanceFlow(in graph, flowIn, flowOut, maxIterations);
int n = NetworkGraph.MatchEnergy(in graph, in state, matchesOut);
```

- union-find（路径压缩 + 按秩合并）；分量编号 = 分量最小节点索引。
- 变更集参数目前仅作 API 兼容（全量重算，节点 ≤4096 可接受）。

### 7.15 RngStream / Calendar

见 §5.2 / §5.3。

---

## 8. 域模块（Domain）

每个域统一模式：**持有数据 → 读接口（供其他域只读）→ 请求处理器（写入口）→ 事实发布（广播）→ tick 槽位 → 存档分节**。

### 8.1 WorldCore

- **职责**：区块加载、确定性地形（值噪声）、采集物散布、移动系统、昼夜时钟、野生回收。
- **拥有**：已加载区块集合、区块差异表（覆盖方块）、路径表、天气/日期相位、`CompPosition/CompMovement/CompDespawnRule`。
- **读接口 `IWorldQuery`**：`GetBlock` / `SampleClimate` / `CostMap`（空）/ `SampleSpawnRule` / `IsCellLoaded`。
- **请求**：`0x110 BlockChangeRequest`（放置/移除；Actor 无效 = 系统行为，跳过可达校验；自然方块移除写 Air 覆盖；石头为不可破坏层）。
- **事实**：`0x118 TerrainChanged`（每区块一条）、`0x119 BlockChanged`、`0x11A TimeOfDayChanged`；`0x11B/0x11C` 预留。
- **地形生成**：
  - 未加载 → Air；差异表覆盖优先；
  - 双八度值噪声 < 0.60 → 草，否则石（2026-10-29 由 0.45 上调，石区占比约 61% → 27%，地图更开阔）；
  - 石区被横/竖两组**周期草径**贯穿（每 32 格一条、3 格宽、中心平滑摆动 ±8 格）——石墙无法把草地围死，玩家可沿草径穿行；
  - 草格上按 `gatherables.scatter_weight` 做**格哈希加权**散布（terrain_id 3 浆果丛 / 4 矿脉）；纯函数、不消耗随机流；
  - **群系（M4）**：`data/biomes/*.json` 7 群系（句柄 1-7，气候带/地面样式/采集物散布）。`BiomeAt(cell)` 纯函数——96 格随机群系单元 + 双八度域扭曲边界，按格哈希加权抽取（温带 40% / 沙漠 14% / 蘑菇地 12% / 秋林 10% / 雪原 10% / 火山 8% / 遗迹 6%），出生半径 120 格强制温带。`SampleClimate()` 返回群系的温/湿度带与句柄（影响体感温度/天气基线）；`GetBlock` 按群系散布表抽采集物（群系表缺省继承全局）。`terrain_weights`/`spawn_rules`/`crops_bonus` 已入数据，待地形比例/自然刷怪/作物加成块接线。
- **移动**：Bresenham 直线；逐格检查阻挡（仅石头），遇阻即停；玩家跨区块触发周边入队。
- **常量**：`LoadRadius=6`、`LoadBudgetPerTick=4`、`BuildReach=3`。
- **存档分节**：`world.region` = base64(zlib(JSON 差异表))。
- **第一版限制**：同步加载（无 C7 线程）、不卸载、单气候带（温带；群系仅驱动表现层地面）、无寻路。

### 8.2 EntityCore

- **职责**：角色生命周期、属性编译、被动/状态/计时器、经验等级、熟练度与方向进度、变异。
- **拥有**：ECS 实体；`EntityState`（Base/Add/Mult/Compiled、TempMods、Exp/Level、Proficiencies、Direction 缓存、随机流缓存、Mutations）。
- **读接口 `IEntityQuery`**：
  `Get` / `GetStats` / `GetPassives` / `GetStatuses` / `IsAlive` / `GetStatView` / `GetStat` / `GetMaxHp` / `HasControlStatus` / `HpPct` / `RaceOf` / `TryConsumeMp` / `DirectionProgress` / `Proficiency` / `RngOf`。
- **请求**：
  - `0x100 DamageRequest`（负值治疗；免疫状态拦截；致死只发一次 0x109）
    - **死亡锁（M0 验收修复）**：结算后若 HP≤0，先置 `state.Dead` 再广播 0x108；
      因此 `on_damaged` 的 `heal` 不能把 0 血“救活”，死亡由本次伤害决定（集成测试
      `致死伤害_不被on_damaged回血复活` 守卫）。
  - `0x101 AttributeChangeRequest`（Add/Mult；带时长进临时表）
  - `0x102 StatusApplyRequest`（apply/remove/consume；护盾消耗走 consume）
  - `0x103 PassiveChangeRequest`（≤20；按优先级降序、ID 升序排序；0x10F）
  - `0x104 SpawnRequest`（区块已加载、格不阻挡；装配种族/职业被动与技能槽；满血满蓝；Needs/Morality 初值）
  - `0x105 ExpGrantRequest`（经验 × ExpRate → 等级；熟练度 → **方向进度脏标记 → 融合检查**；proficiency 途径知识检查）
- **事实**：`0x108/0x109/0x10A/0x10B/0x10C/0x10D/0x10E/0x10F`。
- **TickEnd**：状态衰减（0x10E）→ 计时器到期 → 临时修正到期 → 死亡回收 → despawn 队列统一回收 + 状态字典清理。
- **属性编译**：
  `compiled = (base + Σ永久add + Σ临时add + Σ状态add + Σ静态被动add) × (Π永久mult × Π临时mult × Π静态被动mult × Π状态mult)`；顺序即契约；`StatCount = 25`。
- **方向进度**（v0.3）：`方向进度[dir] = Σ 该方向技能熟练度`；脏标记重算；中立技能不计。
- **存档分节**：`entities.list` = `{id, exp, level, proficiencies, mutations}`（方向进度为衍生数据，读档重算）。

### 8.3 CombatCore

- **职责**：平 A、技能施放、投射物、伤害管线、死亡归因、掉落。
- **拥有**：`CompSkills/CompProjectile/CompLoot`；攻击锁目标表；投射物路径表；掉落随机流缓存。
- **读接口 `ICombatQuery`**：`Cooldown` / `AttackSpeed` /（`IsCasting` 预留）。
- **请求**：`0x120 SkillEffectRequest`（displace/summon/revive 目前为桩）、`0x121 ProjectileSpawnRequest`。
- **事实**：`0x128 SkillCast`、`0x129 Hit`、`0x12A Kill`、`0x12B LootDropped`、`0x12C ProjectileHit`。
- **C1 路由**：`OnBasicAttackCommand(actor, target)` 设锁目标；`OnCastSkillCommand(actor, slot, dir8)` 校验（非控制/冷却/蓝量/射程）→ 0x128 → 投射物或立即结算。
- **死亡**：`0x109` → 0x12A → 掉落表（luck = **击杀者幸运**）→ 0x12B → **逐条发 0x160 入击杀者背包**
  （M0 落地：第一版无地面掉落实体；From = Invalid 世界源，reason = Pickup）。
- **第一版限制**：施法时间未生效（`cast_time_ticks` 读取但未排程）；技能目标锁定 = 平 A 锁目标；0x120 三种动作桩。

### 8.4 ItemCore

- **职责**：库存/装备/合成/知识位集；**一切物品移动的唯一写入口**。
- **拥有**：`_inventories`（owner → 栈条目，槽位首配）、`_equipped`（槽 1 武器 / 2 护甲 / 3 饰品）、`_knowledge`（KnowledgeBitset）、`_craftJobs`。
- **读接口 `IItemQuery`**：`Count` / `HasItem` / `HasCapacity`（恒 true）/ `GetEquipped` / `HasKnowledge` / `MaxToolTier` / `ConsumeOne`。
- **请求**：`0x160 TransferRequest`（源不足/目标满 → 拒绝并回滚）、`0x161 CraftRequest`（知识位集门槛 + 材料校验 → 工时任务）、`0x162 EquipRequest`、`0x163 KnowledgeGrantRequest`（source: 0 书 / 1 导师 / 2 任务 / 3 熟练度 / **4 融合**；书来源消耗对应书）。
- **事实**：`0x168/0x169/0x16A/0x16B`。
- **TickEnd**：合成任务到期 → 产出 0x160 → 0x169。
- **常量**：`MaxSlots = 96`。
- **存档分节**：`items.inventories/equipped/knowledge`。
- **第一版限制**：装备 `stat_contrib` 未接线（物品 schema 暂无该字段；装备修正预留给武器被动 0x103）。

### 8.5 SurvivalCore

- **职责**：饥饿/口渴/体温/触底状态与伤害、进食饮水用药、疾病扩展位。
- **拥有**：`CompNeeds`、疾病实例表、触底掩码、需求桶缓存。
- **读接口 `ISurvivalQuery`**：`GetNeeds` / `AmbientTemperature` / `HasDisease`。
- **请求**：`0x130 ConsumeRequest`（food/drink/medicine；标签校验；消耗经 0x160）。
- **事实**：`0x138 NeedChanged`（百分比桶变化才发）、`0x139 Starving`、`0x13C NeedCritical`、`0x13A/0x13B`（疾病扩展）。
- **常量**：饥饿 3 游戏日耗尽、口渴 2 游戏日；体温逼近步长 1/64；食物 +0.3、水 +0.4；触底每 300 tick 环境伤害 10。
- **状态**：若数据表存在 `status:starving/dehydrated/cold/heat` 则触底时施加（当前已提供 4 个状态表）。
- **第一版限制**：需求值不入存档（读档重置满）；无衣物/篝火修正；疾病仅结构。

### 8.6 GatheringCore（v0.3 新增）

- **职责**：采集物再生计时与采集结算。
- **读接口 `IGatherQuery`**：`IsGatherable(cell, out id)` / `RespawnTick(cell)`。
- **请求**：`0x1C0 GatherRequest`（校验：区块已加载、格为采集物、距离 ≤2、持有工具等级 ≥ 需求、采集熟练度 ≥ 需求 → 掉落抽取（luck = 采集者幸运）→ 0x160 入包 → 0x110 置空 → 可再生类写再生计时 → 0x105 熟练度 → 0x1C8）。
- **事实**：`0x1C8 Gathered`、`0x1C9 GatherableRespawned`。
- **Tick**：轮转扫描再生记录（每 tick 预算 16），格仍空 → 0x110 恢复地形 → 0x1C9；建造占格（0x119）使再生作废。
- **常量**：`GatherReach=2`、`RespawnBudgetPerTick=16`。
- **存档分节**：`gather.respawns`（绝对 tick）。
- **第一版限制**：采集速度即时（无动画计时）；矿脉采完不复生。

### 8.7 FarmCore

- **职责**：地块与作物生长（湿度/气候/虫害）。
- **读接口 `IFarmQuery`**：`GetPlot` / `GetMoisture` / `IsMature`。
- **请求**：`0x140 PlantRequest`（种子标签、季节气候）、`0x141 WaterRequest`、`0x142 HarvestRequest`（成熟 → 产物 0x160 → 0x14A）。
- **事实**：`0x148 CropGrown`、`0x149 CropPest`、`0x14A CropHarvested`。
- **Tick（每 10 tick，plotId 升序）**：湿度蒸发 → 虫害抽取（1/500）→ 生长 `B + 湿度 × 气候因子 × (1−虫害)`。
- **常量**：`GrowthInterval=10`、`BaseGrowthPerTick=FromRatio(1, 36000)`、蒸发 1/50、虫害概率 1/500。
  - **M0 修复**：`BaseGrowthPerTick` 早先写成 `Fp32.One / Fp32.FromInt(36000)`，分母超 Fp32 量程导致
    FarmCore 静态构造抛 `SimException`（农场路径从未被测试触发）。已改 `Fp32.FromRatio(1, SimClock.TicksPerDay)`。
- **存档分节**：`farm.plots`。
- **第一版限制**：**种子 → 作物映射缺失**（物品表无 `crop_ref`），种植出的是"通用作物"（可生长成熟、收获无产物）；土壤肥力恒 1；单阶段成熟。

### 8.8 BreedCore

- **职责**：孟德尔繁殖、抓捕/驯服、蛋与孵化（结构就位）。
- **读接口 `IBreedQuery`**：`GetGenome` / `GetTameness` / `IsBreedReady`。
- **请求**：`0x150 BreedRequest`（冷却 + 基因表 + 杂交 + 0x158；人形繁殖上报 0x180）、`0x151 TameAttemptRequest`（成功率 = 0.25 + 失血% × 0.005×100 + 工具 tier × 0.1）、`0x152 HatchRequest`（桩）。
- **事实**：`0x158 OffspringBorn`、`0x159 EggLaid`（未接线）、`0x15A Tamed`、`0x15B Escape`。
- **订阅**：`0x158` 转 `0x104`；`0x10A` 按 correlation 挂接 `CompGenome`；`0x138` 喂食回升驯服度。
- **Tick**：孵化到期（自动 0x158）+ 每 3600 tick 驯服度衰减与逃逸判定（低于 0.2 时 1/3）。
- **存档分节**：`breed.cooldowns/eggs`。
- **第一版限制**：**卵生分支未接线**（所有繁殖直接 0x158）；蛋记录表存在但无来源；跨种族结果随机性简化。

### 8.9 EconomyCore

- **职责**：城镇库存、动态物价、挂单撮合、交易结算。
- **读接口 `IEconomyQuery`**：`Price` / `Stock` / `CanTrade`（恒 true，道德封锁扩展位）。
- **请求**：`0x170 TradeRequest`（买：金币与城镇库存；卖：物品与城镇金币池）、`0x171 OrderPlaceRequest`。
- **事实**：`0x178 TradeCompleted`、`0x179 PriceChanged`（1/100 量化）、`0x17A OrderFilled`。
- **Tick（每 10 tick）**：订单按 (物品, CompareOrder) 排序撮合 → 价格更新。
- **货币**：`item:gold`（`Currency` 标签）。
- **存档分节**：`economy.towns/orders`。
- **第一版限制**：单城镇（id=1）；需求基线恒 100；价格只对"城镇有库存记录"的物品更新；撮合价 = 卖方限价。

### 8.10 MoralityCore

- **职责**：行为计分、阈值状态机、通缉/敌视、每日衰减。
- **读接口 `IMoralityQuery`**：`Morality` / `State` / `IsHostile`。
- **请求**：`0x180 ActReportRequest`（唯一计分入口；delta 查行为表，0 = 未定义 → 拒绝）。
- **事实**：`0x188 MoralityChanged`、`0x189 BountyMarked`、`0x18A FactionHostilityChanged`。
- **状态机**：≥0 正常；<0 警惕；<−200 敌视；<−500 通缉。
- **Tick**：每游戏日对负道德 +10 向 0 回移。
- **行为表**（data/morality）：偷窃 −50、破坏 −30、杀 NPC −80、养殖人形 −100、帮助 +20、捐赠 +10。
- **存档分节**：`morality`（实体 → 道德值）。

### 8.11 AICore

- **职责**：效用决策、任务队列、小队接口（桩）。
- **读接口 `IAIQuery`**：`HasTask` / `ScheduleState` / `SquadLeader`。
- **请求**：`0x190 TaskAssignRequest`（队列 ≤8）、`0x191 SquadOrderRequest`（桩）。
- **Tick（每 10 tick，分桶 `id % 10 == tick % 10`）**：
  1. 未驯服实体在 6 格内锁定玩家 → 平 A + 追击（替代 M0 脚本）；追击落点为玩家 8 邻域内
     离自己最近的可行格（M0 无实体碰撞；避免与玩家叠格；全被挡时原地停留）；
  2. 否则在 8 格内找最近采集物 → 发 `0x1C0` + 移动；
  3. 否则原地。
- **第一版限制**：无寻路、无作息表、无小队、无 NPC 自主种田/交易。

### 8.12 AutoCore

- **职责**：机器放置、网络连接、加工循环。
- **读接口 `IAutoQuery`**：`Machine` / `Energy`（0）/ `Connected`（false）。
- **请求**：`0x1A0 MachinePlaceRequest`、`0x1A1 NetworkConnectRequest`。
- **事实**：`0x1A8 MachineStateChanged`、`0x1A9 NetworkChanged`、`0x1AA`（预留）。
- **Tick（每 10 tick，machineId 升序）**：加工机到期 → 输出（0x160）→ 状态迁移。
- **第一版限制**：**输入/输出库存未接线**（无箱子/管道，输出 0x160 的 From/To 均为 Invalid = 不落地）；无能源网/逻辑电路/刷怪塔。

### 8.13 QuestCore

- **职责**：任务状态机、目标推进、奖励三通道；主线纯引导无强制（v0.3）。
- **读接口 `IQuestQuery`**：`State`（0 未接 / 1 进行 / 2 完成）/ `Objective` / `IsCompleted`。
- **请求**：`0x1B0 QuestAcceptRequest`、`0x1B1 QuestProgressRequest`（index 0xFF = 对话推进阶段）。
- **事实**：`0x1B8 QuestAccepted`、`0x1B9 QuestProgressed`、`0x1BA QuestCompleted`、`0x1BB RewardGranted`。
- **目标订阅**：`0x12A` 击杀、`0x168` 收集、`0x1C8` 采集、`0x119` 建造、`0x14A` 收获、`0x178` 交易。
- **奖励**：经验 0x105、物品 0x160、Boss 天赋被动 0x103 → 0x1BB。
- **存档分节**：`quests.owners`。
- **第一版限制**：动态任务模板已解析进 DTO，但**公告板刷新未实现**；无前置任务校验（`prerequisites` 未解析）；限时目标未实现。

---

## 9. 内容数据表

### 9.1 表清单（`data/`）

| 目录 | 表 | 句柄 | 说明 |
|---|---|---|---|
| races/ | 种族 | ushort | 主属性、被动、初始技能、direction |
| classes/ | 职业 | ushort | 技能槽、被动、exp_curve、direction |
| skills/ | 主动技能 | ushort | 冷却/蓝耗/目标/投射物/效果/条件/direction |
| passives/ | 被动 | **uint** | `{source, trigger, priority, conditions, effects}` DSL |
| statuses/ | 状态 | ushort | 层数/叠加规则/修正/护盾/控制类型 |
| items/ | 物品 | ushort | **四分类** main_category + tags + tool_tier + block_id + interact_kind + use_effects |
| loot_tables/ | 掉落表 | **uint** | 权重/数量/稀有/嵌套 |
| knowledge/ | 知识 | ushort | 四途径 unlock_paths + recipes_unlocked（M0 补 5 条：book/proficiency/npc/quest/多途径） |
| knowledge/fusions.json | 融合规则 | — | **数组根**；双方向阈值 → 解锁知识 |
| gatherables/ | 采集物 | ushort | 可再生/矿脉、terrain_id、loot_table、respawn_ticks、scatter_weight |
| crops/ | 作物 | ushort | 阶段、产物、环境要求、抗虫 |
| genes/ | 基因表 | ushort | 位点：等位基因/显性/变异率/跨种族扰动 |
| machines/ | 机器 | ushort | 类别/能源/加工配方 |
| quests/ | 任务 | ushort | main/side/dynamic；阶段目标与奖励；dynamic_params |
| mutations/ | 变异 | ushort | 四触发类别/权重/遗传率/治疗道具（M0 补 5 条，覆盖 random/env/drug/heredity） |
| recipes/ | 配方 | ushort | 输入/产物/工作站/知识门槛/工时 |
| economy/ | 物价 | — | item_id/base/k/min/max |
| morality/ | 行为 | — | act_type/delta |
| curves/ | 曲线 | — | exp 曲线（构建期预计算经验表） |
| constants.json / world_options.json | 全局 | — | **尚未解析**：常量取 `SimClock` 默认值，世界选项 M1+ 接入 |

### 9.2 句柄化与确定性

- 内容 ID 在加载期按 **ID 字符串序数升序**分配句柄（1 起，0 = 无效）；文件枚举顺序无关。
- 运行期**不比较字符串**（除装配期 `IdOf`）。
- 被动/掉落表句柄为 `uint`（1 起）；其余为 `ushort`。
- DTO 数组行序 = JSON 内顺序 = 遍历顺序契约。

### 9.3 校验（ContentDB + Validator）

启动时全量校验，任何错误 → 拒绝启动并列出全部错误：

1. JSON 语法与字段类型
2. ID 前缀（`race:` / `class:` / …）与全局唯一
3. 引用完整性（被动→状态/技能；掉落表→物品；采集物→掉落表/种子；作物→基因表/产物；配方→物品/知识/工作站；任务→目标/奖励；融合→知识）
4. 枚举合法性（触发点、原语、条件 op、direction、tags、stack_rule、targeting…）
5. 数值域（概率 0-1、堆叠 ≥1、时长 ≥0、可放置必有 block_id、interact_kind 需 interactable 标签、矿脉不得配 respawn_ticks、静态被动禁事件型原语…）
6. 互斥（融合方向对去重、采集物 terrain_id 唯一）

### 9.4 新增一条内容（零代码）

1. 在对应目录加 JSON；
2. `dotnet test` 或运行 `content-validate`（待建 CLI）通过校验；
3. 在游戏中通过句柄使用。

示例（新增一种可采集草药）：

```json
// data/items/herb.json
{ "id": "item:herb", "name_key": "item.herb", "main_category": "consumable",
  "tags": ["edible", "medicine"], "direction": "gather", "stack_size": 99,
  "tool_tier": 0, "equip_slot": "none", "knowledge_req": "", "price_base": "4", "capture_power": 0 }

// data/loot_tables/herb.json
{ "id": "loot:herb", "entries": [
  { "item_id": "item:herb", "weight": 100, "count_min": 1, "count_max": 2,
    "rare": false, "conditions": [], "nested_table": "" } ] }

// data/gatherables/herb_patch.json
{ "id": "gatherable:herb_patch", "name_key": "gatherable.herb_patch",
  "category": "renewable", "terrain_id": 5, "tool_tier": 0, "proficiency_req": 0,
  "loot_table": "loot:herb", "respawn_ticks": 18000, "seed_item": "", "scatter_weight": 8 }
```

---

## 10. 事件与命令速查

### 10.1 事件 ID 分段（`EventIds`）

| 段 | 域 | 请求（Directed） | 事实（Broadcast） |
|---|---|---|---|
| 0x001 | Infra | — | TickEnd |
| 0x100-10F | EntityCore | 100 Damage / 101 Attribute / 102 Status / 103 Passive / 104 Spawn / 105 Exp | 108 Damaged / 109 Died / 10A Spawned / 10B LevelUp / 10C Mutation / 10D StatusApplied / 10E StatusRemoved / 10F PassiveChanged |
| 0x110-11F | WorldCore | 110 BlockChange | 118 TerrainChanged / 119 BlockChanged / 11A TimeOfDay / 11B Season / 11C Weather |
| 0x120-12F | CombatCore | 120 SkillEffect / 121 ProjectileSpawn | 128 SkillCast / 129 Hit / 12A Kill / 12B LootDropped / 12C ProjectileHit |
| 0x130-13F | SurvivalCore | 130 Consume | 138 NeedChanged / 139 Starving / 13A DiseaseContracted / 13B DiseaseCured / 13C NeedCritical |
| 0x140-14F | FarmCore | 140 Plant / 141 Water / 142 Harvest | 148 CropGrown / 149 CropPest / 14A CropHarvested |
| 0x150-15F | BreedCore | 150 Breed / 151 Tame / 152 Hatch | 158 OffspringBorn / 159 EggLaid / 15A Tamed / 15B Escape |
| 0x160-16F | ItemCore | 160 Transfer / 161 Craft / 162 Equip / 163 KnowledgeGrant | 168 ItemTransferred / 169 Crafted / 16A KnowledgeUnlocked / 16B Equipped |
| 0x170-17F | EconomyCore | 170 Trade / 171 OrderPlace | 178 TradeCompleted / 179 PriceChanged / 17A OrderFilled |
| 0x180-18F | MoralityCore | 180 ActReport | 188 MoralityChanged / 189 BountyMarked / 18A FactionHostilityChanged |
| 0x190-19F | AICore | 190 TaskAssign / 191 SquadOrder | 198 TaskCompleted / 199 DialogueStarted |
| 0x1A0-1AF | AutoCore | 1A0 MachinePlace / 1A1 NetworkConnect | 1A8 MachineStateChanged / 1A9 NetworkChanged / 1AA ItemThroughPipe |
| 0x1B0-1BF | QuestCore | 1B0 QuestAccept / 1B1 QuestProgress | 1B8 QuestAccepted / 1B9 QuestProgressed / 1BA QuestCompleted / 1BB RewardGranted |
| 0x1C0-1CF | GatheringCore | 1C0 GatherRequest | 1C8 Gathered / 1C9 GatherableRespawned |

> 定向请求的**所有者绑定**（一个类型只能绑定一个处理器）见 `SimEngine.Create` 第 7 步。

### 10.2 命令 ID（`CommandIds`）

| ID | 命令 | A | B | 载荷/说明 |
|---|---|---|---|---|
| 1 | MoveTo | x | y | Bresenham 直线 |
| 2 | StopMove | — | — | |
| 3 | CastSkill | 槽 0-3 | 方向 0-7 | |
| 4 | BasicAttack | 目标 EntityId | — | |
| 5 | Interact | 目标 EntityId | — | 预留 |
| 6 | PlaceBlock | x | y | Payload = blockId |
| 7 | RemoveBlock | x | y | |
| 8 | UseItem | itemId | — | 按标签路由 0x130 |
| 9 | DropItem | itemId | 数量 | 0x160 |
| 10 | Equip | itemId | — | 槽位来自物品表 |
| 11 | Craft | recipeRef | 次数 | 0x161 |
| 12 | BreedRequest | 亲本 A | 亲本 B | 0x150 |
| 13 | TameAttempt | 目标 EntityId | 道具 itemId | 0x151 |
| 14 | TalkTo | 目标 | — | 预留 |
| 15 | SquadOrder | 枚举 | — | 预留 |
| 16 | TradeAction | itemId | 数量 | 买/卖由 Actor 值奇偶决定（简化，见 §13） |
| 17 | QuestChoice | questRef | 选项 | 0x1B1 |
| 18 | EatDrink | itemId | — | 0x130 |
| 19 | Gather | x | y | Payload = 工具 itemId |
| 20 | Unequip | 槽位 1-3 | — | M1：0x162 卸下并回滚 stat_contrib |

---

## 11. 组件与属性键速查

### 11.1 StatKey（`EntityCore.StatCount = 25`，下标 0 闲置）

| 值 | 键 | 说明 |
|---|---|---|
| 1-4 | Str / Agi / Int / Vit | 主属性 |
| 5-8 | MaxHp / MaxMp / HpRegen / MpRegen | 资源 |
| 9-11 | Attack / Armor / Resist | 攻防 |
| 12-13 | MoveSpeed / AttackSpeed | 速度 |
| 14-15 | CritChance / CritMult | 暴击 |
| 16-17 | Lifesteal / Reflect | 吸血/反弹 |
| 18-22 | DamageOut / CooldownMult / CostMult / DropRate / ExpRate | 修正项 |
| 23 | ShieldPool | 护盾 |
| **24** | **Luck** | **v0.3：仅影响掉落稀有件权重** |

### 11.2 关键常量总表

| 常量 | 值 | 位置 |
|---|---|---|
| TicksPerDay / SeasonLenDays | 36000 / 10 | SimClock |
| 区块大小 / 加载半径 / 加载预算 | 32 / 6 / 4 | ChunkPos / WorldCore |
| 建造距离 / 采集距离 | 3 / 2 | WorldCore / GatheringCore |
| 每角色被动上限 | 20 | EntityCore |
| 背包槽上限 | 96 | ItemCore |
| 攻击索敌 / 采集搜索半径 | 6 / 8 | AICore |
| 效用/生长/机器/物价周期 | 10 tick | 各域 |
| 触底环境伤害 | 每 300 tick 10 | SurvivalCore |
| 繁殖冷却 / 驯服衰减周期 | 1 游戏日 / 3600 tick | BreedCore |
| 抓捕基础成功率 | 0.25 | BreedCore |
| 道德阈值 | 0 / −200 / −500 | MoralityCore |
| 存档槽位 | 5 | SaveSystem |

---

## 12. 存档系统

### 12.1 组成（M1：schema v2 + 备份/迁移）

```
SimEngine.SaveGame(slot, kind) → SaveSystem.Save
  ├─ SaveWriter.Root = { version: 2, meta, world, entities, items, survival, … }
  ├─ 旧槽位 → DirectoryBackupStore（Auto 5 / Manual 3 / Upgrade 1）
  ├─ 后端.Write(slot, coreBytes, regionBytes, 2)
  └─ JsonFileBackend:
       saves/slot<N>/meta.json    (JSON + checksum)
       saves/slot<N>/region.rcg   (当前为空;地形差异在 world 分节)
```

- 校验和：`FNV-1a64(core) ^ FNV-1a64(region) ^ version`；写盘 = 临时文件 + `File.Replace`。
- 读档：校验失败 → 回退最近备份并重试；版本低于 2 → 迁移链（v1→v2）并做升级备份。
- 自动存档：`SimEngine.EnableAutoSave(slot, intervalTicks)`，默认表现层每 10 现实分钟写槽 2。
- 实体全量（位置/HP/需求/状态/计时器/被动/永久修正/驯服/基因/RNG）；`meta` 存 tick/种子/玩家/RNG。
- `SaveSystem.MaxSlots = 5`，槽位 1-5。M1 细节见 `M1实现文档.md` §2.1。

### 12.2 分节表

| 分节 | 写入者 | 内容 |
|---|---|---|
| `world` | WorldCore | 区块差异表（base64 zlib JSON） |
| `entities` | EntityCore | exp / level / proficiencies / mutations |
| `items` | ItemCore | 库存 / 装备槽 / 知识位集 |
| `gather` | GatheringCore | 再生计时 |
| `farm` | FarmCore | 地块表 |
| `breed` | BreedCore | 繁殖冷却 / 蛋记录 |
| `economy` | EconomyCore | 城镇库存/价格 / 订单 |
| `morality` | MoralityCore | 实体道德值 |
| `quests` | QuestCore | 任务实例 |

**未持久化**：SurvivalCore 需求值（读档重置满）、AICore 任务、AutoCore 机器、投射物/攻击锁/临时修正（tick 内瞬态）。

### 12.3 换 SQLite 后端

实现 `ISaveBackend`（`Write` / `Read` / `Exists`），在 `SimEngine.Create` 的 `saveRoot` 之外替换 `JsonFileBackend` 即可。设计契约见 `技术设计/06`（`meta.db` DDL + `.rcg` 二进制格式）；迁移链 `SaveSystem.SchemaVersion` 为版本号。

---

## 13. 已知限制与实现偏差

> **M1 变更说明（2026-10-24）**：本节为 M0 快照。M1 已解决/变化：存档 v2（全量实体 + 备份 + 迁移 + 故障注入 + 自动存档）、状态 tick_effects、装备 `stat_contrib`（按来源回滚）、建造材料原子消耗/拆除返还、天气/季节事件与生存温度、疾病潜伏/治愈、驯服宠物跟随/子代归属、AI 分桶节流修复。剩余限制以 `M1实现文档.md` §4 为准。

### 13.1 实现偏差（代码 vs 设计文档）

| # | 设计 | 实现 | 影响 |
|---|---|---|---|
| 1 | Region 文件 `.rcg` 二进制（zlib + CRC） | 地形差异以 zlib JSON 存于 meta 的 `world` 分节；`region.rcg` 为空 | 存储体积略大；格式待 SQLite 后端统一切换 |
| 2 | 区块生成/加载走 C7 工作线程 | SimCore 生成仍同线程同步（纯函数）；**表现层 SDF 计算已走 C7 工作线程**（`GameCore.SdfJobSystem`，1 线程） | 区块生成加载仍有微卡顿；SDF 主线程零阻塞 |
| 3 | 采集物按群系权重散布（biomes.gatherable_scatter） | 草格 + 格哈希按 `scatter_weight` 散布；biomes 表未加载 | 单群系下等价；多群系需补 biomes 解析 |
| 4 | 卵生/孵化（0x159/0x152） | 全部繁殖直出 0x158；蛋表/孵化 tick 就位但无来源 | 卵生种族表现缺失 |
| 5 | 加工机消耗输入/产出输出入库存 | 输出 0x160 的 From/To 均为 Invalid（不落地）；输入恒通过 | 机器仅状态机演示 |
| 6 | 动态任务公告板每游戏日刷新 | `dynamic_params` 已解析进 DTO，刷新逻辑未实现 | 动态任务不可玩 |
| 7 | 装备 `stat_contrib` 落地 0x101 | 物品 schema 无该字段；装备无属性效果 | 装备仅知识/槽位校验 |
| 8 | 施法时间（cast_time_ticks）排程 | 读取但忽略 | 瞬发 |
| 9 | SimContext 统一注入 | 域模块经构造函数注入读接口；`SimContext` 保留未构造 | 无行为差异 |
| 10 | 技能指向性（方向/目标格） | 技能目标 = 平 A 锁定目标 | 指向性技能未实现 |
| 11 | 种子 → 作物映射 | 物品表无 `crop_ref`，种植出通用作物（收获无产物） | 农业闭环缺产物 |
| 12 | 存档 SQLite + 滚动备份 + 迁移链 | JSON 文件后端；无备份轮转/迁移 | 开发期可用；发布前补齐 |
| 13 | CI analyzer（禁 float/禁 Godot 引用）+ 确定性回归 | **已实现**：`tools/SimCore.Analyzers`（SIM0001-0004 Error）、`DeterminismTests` SHA256 基线、`tools/ci.ps1|sh`、覆盖率门禁 | M0 完成 |
| 14 | TradeAction 买/卖 | 以 Actor 值奇偶决定方向（临时约定） | 命令载荷需扩展字段 |

### 13.2 第一版简化（不影响架构，后续铺量）

- 单群系、2 种基础方块 + 2 种采集物地形；无矿脉层级。
- 移动为直线（Pathfinding 未接线）；AI 无寻路。
- 状态效果无 DoT/HoT（`tick_effects` 尚未解析，`StatusDto.TickEffects` 恒为 null）。
- 疾病仅结构；变异仅随机途径（环境/药物/遗传入口未接线）。
- 阵营/声望/通缉后果（守卫追击、商店封锁）未接线。
- 技能 0x120（位移/召唤/复活）为桩。
- 编译期未接入 analyzers；`float` 目前靠人工审查。

---

## 14. 扩展指南

### 14.1 新增内容（零代码）

见 §9.4。要点：ID 前缀、引用必须存在、数值域合法；跑一次测试即完成校验。

### 14.2 新增被动（零代码）

```json
// data/passives/berserker_rage.json
{ "id": "passive:berserker_rage", "name_key": "passive.berserker.rage",
  "source": "class:berserker", "trigger": "on_damaged", "priority": 100,
  "conditions": [ { "op": "hp_pct_lt", "value": 30 } ],
  "effects": [ { "primitive": "stat_mult", "stat": "attack", "value": "1.2" },
                { "primitive": "apply_status", "status": "status:rage", "duration_ticks": 300 } ] }
```

### 14.3 新增一条融合规则（零代码）

在 `data/knowledge/fusions.json` 数组追加：

```json
{ "id": "fusion:gather_herd_feed", "dir_a": "gather", "dir_b": "herd",
  "min_a": 80, "min_b": 80, "unlock_knowledge": "knowledge:wild_feed" }
```

### 14.4 新增事件类型

1. 在 `EventIds` 对应段选空闲 ID（每域 16 个预留）；
2. 在所属域 `Events.cs` 定义 `readonly struct` 载荷（`unmanaged`）；
3. 若跨域使用 → 放 `Infra/EventPayloads.cs`；
4. 在 `SimEngine.Create` 注册 `SubscribeDirected`（请求）或 `Subscribe`（事实）；
5. 更新本文 §10.1 与 `技术设计/01 §1.7`。

### 14.5 新增机制模块（须满足 Mech 四条规则）

1. 新建 `Mech/Xxx.cs`，只引用 `Infra` / `Components` / `Content`；
2. 纯函数 + 传入 `ref RngStream`；状态若必须有，只持自身结构；
3. 写单测（黄金样本 + 边界）；
4. 说明"为什么不是已有模块的组合"（架构 ADR-0012）。

### 14.6 新增域模块

1. 新建 `Domain/XxxCore/XxxCore.cs` + `Events.cs`；
2. 定义 `IXxxQuery` 读接口（只读、无副作用）；
3. 请求处理器：校验 → 变更自身状态 → 发布事实；**写别的域一律发请求事件**；
4. tick 逻辑：从固定列表里拼接纯函数；遍历先排序；
5. 选一个固定 tick 顺位插入 `SimEngine.Tick`（顺序即 ABI）；
6. 在 `SimEngine.Create` 第 5 步构造、第 7/8 步注册；
7. 实现 `ISaveSource` 并注册存档分节；
8. 更新本文 §8/§10、`技术设计/04`、`01 §1.7`。

### 14.7 接入手柄/新输入

表现层把设备输入翻译成 §10.2 的命令即可；SimCore 不感知设备。

---

## 15. 测试与验收

### 15.1 当前测试布局

| 文件 | 覆盖 |
|---|---|
| `Infra/Fp32Tests` | 舍入/溢出/解析黄金样本 |
| `Infra/RngStreamTests` | 序列黄金样本、Fork 独立性、分布 |
| `Infra/EcsTests` | Archetype 迁移/遍历顺序/despawn 回收 |
| `Mech/GridMathTests` | 邻域序、区块换算、LOS |
| `Mech/TimerSystemTests` | 到期顺序、覆盖语义 |
| `Mech/StatusEffectStackTests` | 栈规则、冲突组、修正合并 |
| `Mech/DamagePipelineTests` | 抗性/护盾/吸血反弹 |
| `Mech/V03MechTests` | 成长曲线、物价、**融合判定**、遗传、变异、寻路、网络图 |
| `Domain/ContentDBTests` | 数据表零错误、句柄与引用 |
| `Domain/IntegrationTests` | 开档、战斗闭环、被动级联、投射物、防御链、确定性回归 |
| `Domain/V03IntegrationTests` | 采集闭环、**融合解锁**、生存闭环（长跑期间治疗保活）、道德、任务、**存档往返** |
| `Domain/M0DomainCoverageTests` | 农场种植/浇水/成熟/收获、繁殖+子代落成+驯服、经济买卖与订单撮合、机器加工与网络连接 |
| `Determinism/DeterminismTests` | `m0_combat.txt` 10,000 tick 命令脚本回放 + SHA256 基线（`baseline.sha256`，漂移需记录理由） |
| `Mech/EffectPrimitivesTests` | 25 原语全量发请求、组合递归、无效目标、深度守卫 |
| `Mech/TriggerDispatcherTests` | 13 个事件触发点、14 个条件 op 真/假、周期分桶、索引维护 |
| `Mech/MutationTableTests` | 四类变异抽取、已持有排除、遗传继承、治疗反查、效果描述 |
| `Mech/KnowledgeGateTests` | 四途径 OR、位集跨块增长、融合阈值/方向索引 |
| `Mech/GrowthCurvesTests` | 经验表/二分边界、熟练度档位、派生属性先加后乘 |
| `Mech/NetworkGraphTests` | 连通分量、流推进、能源匹配 |

### 15.2 加测试的约定

- 集成测试用 `SimEngine.Create(DataDir(), seed)` + `StartNewGame`；
- 需要稳定地形/采集物时**跨种子扫描**（散布是格哈希概率）；
- 断言优先用事件计数 + 组件值；
- 每个机制模块至少：黄金样本 1 个、边界 2 个、确定性断言 1 个。

### 15.3 验收基线

- `dotnet test` 全绿（当前 **115 过 / 1 跳过**）；
- 总行覆盖率 **75.72%**（门禁 ≥70%），Mech 行覆盖率 **93.07%**（门禁 ≥90%）；
- `dotnet build Utopia.sln` 零错误（analyzer 为 Error）；
- 确定性夹具 `m0_combat.txt` 哈希与 `baseline.sha256` 一致；
- `tools/ci.ps1`（或 `ci.sh`）全流程通过：content-validate → build/analyzer → tests+coverage → Game.Tests → Godot headless 冒烟；
- 表现层 M0 原型可运行：`--demo` / `--input-demo` / `--death-demo` 自检通过（见 `文档/M0表现层实现文档.md`）。

---

## 16. 附录：文件索引

### 16.1 Infra

| 文件 | 内容 |
|---|---|
| `Fp32.cs` | Q16.16 定点数 |
| `RngStream.cs` | 随机流 + RngSalts |
| `Clock.cs` | SimClock / Calendar / WeatherTable / IClockConfig |
| `TickArena.cs` | tick 载荷暂存 |
| `EventBus.cs` | 总线实现 + IEventBus |
| `SimEvent.cs` | SimEvent / EventIds / SimCommand / CommandIds |
| `EventPayloads.cs` | 跨域载荷（属性/状态/伤害/技能动词/采集/行为上报） |
| `EntityId.cs` | 实体 ID |
| `Geometry.cs` | Cell / ChunkPos |
| `SimException.cs` / `SimLog.cs` | 异常与日志 |

### 16.2 机制模块文件

`Mech/`：`GridMath` `TimerSystem` `StatusEffectStack` `DamagePipeline` `EffectPrimitives` `TriggerDispatcher` `GrowthCurves` `PricingModel` `KnowledgeGate` `LootTable` `GeneticsEngine` `MutationTable` `Pathfinding` `NetworkGraph`。

### 16.3 域模块文件

`Domain/`：`WorldCore` `EntityCore` `CombatCore` `ItemCore` `SurvivalCore` `GatheringCore` `FarmCore` `BreedCore` `EconomyCore` `MoralityCore` `AICore` `AutoCore` `QuestCore`（多数含 `Events.cs`）。

### 16.4 与设计文档的映射

| 设计文档 | 本文对应 |
|---|---|
| `技术设计/01` 通信矩阵 | §3、§4、§10 |
| `技术设计/02` 基础设施/ECS | §5、§6 |
| `技术设计/03` 机制模块 | §7 |
| `技术设计/04` 域模块 | §8 |
| `技术设计/05` 数据表 Schema | §9 |
| `技术设计/06` 存档 | §12 |
| `技术设计/07` 表现层/SDF | 不在 SimCore 范围（GDScript + SimHost） |
| `技术设计/08` 线程/CI/里程碑 | §13、§15 |

---

## 更新记录

| 日期 | 内容 |
|---|---|
| 2026-10-23 | v1.0：完整 SimCore 实现文档（13 域 / 16 机制 / 内容表 / 存档 / 限制 / 扩展指南）；修正击杀掉落 luck 取击杀者；全量测试 87 通过 |
| 2026-10-23 | v1.1（M0 完成）：新增表现层桥接只读 API（Entities/Items/CopyInventory/GetOverride/SpawnMonster/GrantItem）；掉落经 0x160 真正入包；死亡锁修复（on_damaged 不可复活）；FarmCore 生长常量溢出修复；AICore 追至相邻格；新增 5 变异 + 1 物品 + 5 知识；CI analyzer/覆盖率/确定性夹具落地；115 通过 / 1 跳过，覆盖率 75.72% / Mech 93.07% |
| 2026-10-24 | **v1.2（M1 完成，增量文档）**：存档 schema v2（全量实体/meta/备份轮转/迁移链/故障注入/自动存档）；状态 tick_effects；天气/季节 + 生存温度/疾病；装备 stat_contrib 来源回滚；建造材料原子消耗/返还；抓捕宠物跟随/繁殖归属；**AI 分桶节流修复（怪物此前从不行动）**；新增 Unequip 命令与 M1 内容；138 通过 / 1 跳过，覆盖率 83.84% / Mech 93.62%。详见 `M1实现文档.md` |
