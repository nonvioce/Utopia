# 02 · SimCore 基础设施与 ECS 框架

> v0.3 同步（2026-10-23）：tick 顺序插入 Gathering；ContentDB 校验/索引增加方向标签与融合规则；StatKey 增 luck（05 §5.2 枚举表）。

## 2.1 Fp32 定点数

确定性模拟的分数运算基石（T-05）。

```csharp
public readonly struct Fp32 : IEquatable<Fp32> {
    public readonly int Raw;                 // Q16.16：低 16 位为小数
    public static Fp32 FromInt(int v);
    public static Fp32 FromRatio(int num, int den);   // 有理数构造，无损
    public static Fp32 operator +(Fp32 a, Fp32 b);    // int 加法，溢出检查（checked）
    public static Fp32 operator -(Fp32 a, Fp32 b);
    public static Fp32 operator *(Fp32 a, Fp32 b);    // (long)乘积 >> 16，四舍五入
    public static Fp32 operator /(Fp32 a, Fp32 b);    // 先左移 16 再除，四舍五入
    public int ToIntRounded();               // 银行家舍入？否——统一 RoundHalfUp（确定性）
    public static Fp32 Min/Max/Abs/Clamp;
}
```

- **舍入**：全部 RoundHalfUp（远离零的一半进位），文档化并进单测黄金样本。
- **溢出**：算术使用 checked 上下文，溢出 = SimException（宁可崩溃不带错）。
- **序列化**：存档/快照存 Raw int；JSON 数据表允许 `"3.5"` 字符串形式，ContentDB 用 decimal 精确解析后转 Fp32。
- **禁令**：SimCore 内 float/double 关键字由 analyzer 直接报错（架构 R-04 的机器守卫）；Fp32 不提供与 float 的隐式/显式转换。
- **量程**：|值| ≤ 32767.999，够用（伤害/价格/成长曲线均在量程内；总量级计数器用 long）。

## 2.2 RngStream（确定性随机流）

算法 xorshift128+（T-04），状态 2×u64。

```csharp
public struct RngStream {
    ulong s0, s1;
    public static RngStream Create(ulong seed);              // SplitMix64 暖机
    public RngStream Fork(ulong salt);                       // 派生子流：s0^=mix(salt)
    public ulong NextU64();
    public uint NextU32();
    public int NextInt(int minInclusive, int maxExclusive);  // 拒绝采样，均匀
    public bool NextChance(int num, int den);                // num/den 概率
    public int NextWeighted(ReadOnlySpan<int> weights);      // 加权抽取（固定顺序遍历）
    public (ulong s0, ulong s1) State { get; }               // 可序列化
    public static RngStream FromState(ulong s0, ulong s1);   // 读档续接（03 §3.1）
}
```

- **实体流分配**：实体创建时 `worldSeed.Fork(entityId + 用途盐)`——伤害暴击/掉落/遗传/变异各有独立盐，互不干扰（架构 ADR-0003"每实体独立 RNG 流"）。
- **确定性**：Fork 与 Next 均为纯位运算；遍历顺序固定（加权抽取用数组遍历，禁字典）。

## 2.3 SimClock 与 Calendar

| 常量（全部可配，默认值） | 值 |
|---|---|
| TicksPerSecond | 30 |
| TicksPerDay | 36000（= 20 现实分钟，T-08） |
| SeasonLenDays | 10 |
| 昼夜相位 | 黎明 0-6000 / 白天 6000-21000 / 黄昏 21000-24000 / 夜晚 24000-36000（tick of day） |

```csharp
public static class Calendar {
    public static int DayOfTick(ulong tick);        // 纯函数
    public static int TickOfDay(ulong tick);
    public static int SeasonOfTick(ulong tick);
    public static bool IsNight(ulong tick);
    public static WeatherSample RollWeather(ref RngStream rng, int season, int biomeClimate);                 // 季节稳态抽样（无当前态）
    public static WeatherSample Advance(ref RngStream rng, in WeatherSample current, int season, int biomeClimate); // 1 tick 马尔可夫转移（03 §3.14）
}
```

纯函数机制模块（架构机制清单），世界天气由 WorldCore 持有采样结果，存档只存"当前天气 + 下次变化 tick"，中间值重算（确定性）。

## 2.4 TickArena（tick 级载荷暂存区）

- **用途**：`SimEvent.Payload` / `SimCommand.Payload` 指向的结构化载荷（掉落列表、基因型、市场订单、JSON 串、路径点数组）。
- **实现**：分块数组（64KB/块）链表，`Alloc<T>(in T value) → uint ref`；每 tick 开始 `Reset()`（游标归零，不逐条释放）；载荷在 tick 内消费完毕（事件同步派发的保证），跨 tick 载荷必须拷贝（如任务状态）。
- **预算**：单 tick 分配超过 256KB 记性能警告（开发期面板）。

## 2.5 EventBus 事件总线实现

```csharp
public interface IEventBus {
    void Publish(in SimEvent ev);                            // 立即同步派发（T-03）
    void Subscribe(ushort type, EventHandler h);             // 静态注册为主（模块装配期）
    void SubscribeDirected(ushort type, EntityId owner, DirectedHandler h); // C5 定向请求
    int Depth { get; }                                       // 递归守卫计数
}
```

- **订阅存储**：`List<EventHandler>[]`（按事件类型索引的数组，装配期注册、运行期只读——零锁、确定性）。
- **派发算法**：`Publish → 若 Depth>3 丢弃+日志；Depth++；若 Flags=Directed 查定向处理器表（owner 实体→所属模块处理器）；否则遍历订阅者数组按注册顺序调用；Depth--`。
- **请求类型 → 所有者处理器注册表**：装配期静态注册（0x100/0x101/0x102/0x103/0x104/0x105 → EntityCore、0x110 → WorldCore、0x120/0x121 → CombatCore、0x160 → ItemCore…）；Directed 事件按 Type 查表派发，Target 仅为载荷上下文（受影响实体；非实体数据填 0）。
- **性能预算**：单 tick 事件总量 ≤2000（含级联）；订阅者回调禁止分配（载荷走 arena）；每个回调 ≤2μs 量级（预算保护见 08）。

## 2.6 ContentDB 与校验

- **DTO 约定**：`data/` JSON → 只读 DTO（record + 数组），加载后构建索引：`Dictionary<string, PassiveDto>`、按 source 分组的被动表、物品/配方/知识索引、基因位点表、触发点/原语合法性表、**方向标签索引（各内容表 direction → 内容 ID 集合）与融合规则索引（dir_a → fusions 规则行，KnowledgeGate fusion 判定用，v0.3）**。
- **校验规则引擎**（启动 + CI 无头校验器 `tools/content-validate` 共用同一代码路径）：
  1. 引用完整性：被动引用的 `trigger` 在触发点枚举内、`effects[].primitive` 在原语注册表内、`status`/`item`/`skill`/`quest`/`recipe` ID 存在、任务引用 NPC 存在；
  2. 枚举合法性：`source` 前缀（`class:`/`race:`/`talent:`/`weapon:`/`boss:`/`mutation:`）合法；
  3. 数值范围：概率 0-1、优先级/数值域、冷却 ≥0；
  4. 唯一性：ID 全库唯一；同 source 被动 ID 前缀匹配（`class:berserker` 的被动必须 `passive:berserker_*`，约定）；
  5. 互斥检查：静态被动（stat_mod）不得携带事件型效果原语（control/displace 等）。
  6. v0.3 新增：`direction` 字段枚举合法（gather/farm/herd/combat/economy/tech，可空=中立）；`knowledge/fusions.json` 规则引用完整（dir 枚举合法、unlock_knowledge 存在、阈值 ≥0）且方向对（a,b）无序去重。
- **热重载**（仅开发）：文件监视 → 重载该表 → 重建索引 → 运行中生效；被热重载的条目不回溯已存实体（记日志）。
- **校验失败**：启动 = 报错退出列出全部错误；CI = 构建失败（架构 8.6 门禁）。

## 2.7 ECS 框架（纪律版，ADR-0006 v0.2 升级）

### EntityId 与 IWorld

```csharp
public readonly struct EntityId {   // uint：高 8 位 generation，低 24 位 index
    public uint Value { get; }
    public static EntityId Invalid;  // 0
}

public interface IWorld {
    EntityId Spawn(ArchetypeId arch);
    void Despawn(EntityId id);                        // 置死亡标记，tick 末回收（防悬垂）
    bool Has<T>(EntityId id) where T : unmanaged, IComponent;
    ref T Get<T>(EntityId id) where T : unmanaged, IComponent;
    void Set<T>(EntityId id, in T value);
    void Add<T>(EntityId id, in T value);             // 跨 archetype 迁移
    void Remove<T>(EntityId id);
    QueryEnumerator Query<A, B, C>(in SimContext ctx); // 见下
}
```

### Archetype-lite 存储

- `ArchetypeId` = 组件类型集（排序后）的哈希；`Archetype` 持 `Type[] + EntityId[] + Column<T>[]`（SoA：每组件一列 `T[]`，追加式分配）。
- **迁移**：Add/Remove = 从源 archetype swap-remove 该行（与末行交换并更新末行实体的位置索引）→ 目标 archetype 追加。
- **实体索引**：`EntityId → (ArchetypeId, row)` 平行数组；generation 防复用悬垂。
- **确定性遍历（关键）**：`Query<A,B,C>` 按 archetype id 升序遍历匹配 archetype；行序 = 由确定性操作序列产生的行序（迁移只做确定性的 swap-remove/append，同输入同布局）；禁止任何"按字典序迭代实体集合"的写法——**迭代顺序只来自存储行序**（架构 R-04 审查点）。
- **系统纯函数纪律**：系统 = 无字段类 + `Tick(in SimContext ctx)`；跨 tick 状态只能存在于组件或机制模块内部结构中。

### 组件目录（第一版 24 个，M0 实现子集）

| 组件 | 字段（unmanaged 标量或固定容量内联数组） | 所有者域 |
|---|---|---|
| CompPosition | Cell cell; byte facing | WorldCore |
| CompMovement | int pathRef; Fp32 speed; Fp32 progress | WorldCore |
| CompStats | Fp32 hp, mp; int statHash; uint modifierVersion | EntityCore |
| CompStatBlock | int baseHash; int additiveHash; int multHash（修饰器栈编译产物，见 03） | EntityCore |
| CompPassives | uint[] passiveRefs（按 优先级,ID 排序） | EntityCore |
| CompStatuses | StatusEntry[] { ushort statusId; int remainingTicks; byte stacks; EntityId source } | EntityCore |
| CompTimers | TimerEntry[] { ushort timerId; ulong dueTick } | EntityCore |
| CompSkills | SkillSlot[] { ushort skillRef; ulong readyTick; int level } | CombatCore |
| CompInventory | int ownerRef（ItemCore 库存表引用） | ItemCore |
| CompGenome | byte[] packedPairs（位点对，见 03 GeneticsEngine） | BreedCore |
| CompTaming | Fp32 tameness; EntityId tamer; byte escapeCooldown | BreedCore |
| CompMorality | int morality; ushort flags | MoralityCore |
| CompNeeds | Fp32 hunger, thirst, bodyTemp, disease | SurvivalCore |
| CompTaskQueue | uint[] taskRefs（AICore 任务表引用） | AICore |
| CompUtility | int[] weights（效用评估缓存） | AICore |
| CompFaction | ushort factionRef; sbyte reputation | MoralityCore |
| CompCrop | int plotRef | FarmCore |
| CompMachine | uint machineRef; byte state | AutoCore |
| CompNetworkNode | uint nodeRef; ushort netKind | AutoCore |
| CompVision | byte[] visibleCache（bitmap） | AICore |
| CompDespawnRule | ushort ruleRef; ulong despawnTick | WorldCore |
| CompAI | ushort brainRef; byte scheduleState | AICore |
| CompLoot | uint[] dropTableRefs | CombatCore |
| CompProjectile | Cell origin, target; Fp32 t; ushort skillRef | CombatCore |

**组件声明位置与补充约定**：

- 组件结构体统一声明于中立命名空间 `SimCore.Components`（纯数据、无依赖）；表中"所有者域"指数据所有权，存储由 IWorld 托管（01 §1.1 依赖规则）。
- 数组类组件（CompPassives/CompStatuses/CompTimers/CompGenome）用固定容量内联数组（≤16/32 条目）保证值语义、`ref` 访问与确定性序列化；超容量由 ContentDB/装配期校验拒绝。
- CompStatuses.remainingTicks=0 表示永久状态（不衰减）；CompTimers.timerId 引擎内建 1-8、0x0100+ 由 ContentDB 分配且全局唯一（03 §3.3）。

## 2.8 SimContext 与系统注册顺序

```csharp
public readonly ref struct SimContext {
    public ulong Tick { get; }
    public IWorld World { get; }
    public IEventBus Bus { get; }
    public TickArena Arena { get; }
    public IContent Content { get; }
    // 读接口（域模块装配时注入，SimEngine 汇总）：IEntityQuery IItemQuery IWorldQuery IEconomyQuery IKnowledgeQuery
}
```

**系统注册顺序（固定，架构 6.1）**：

```
World → Survival → Gathering → AI → Combat → Farm → Breed → Auto → Economy → Morality → Quest
   ↑ 每域内部：请求处理器 → 系统 tick → 事实发布（同域内顺序同样固定）
之后：TriggerDispatcher.PeriodicScan（on_tick/on_move 周期型触发，每 K=10 tick 一轮，见 03）
最后：TickEnd(0x001) 广播（EntityCore 状态收敛与快照产出信号）→ 快照产出
```

补充：EntityCore/ItemCore 为存储型所有者，无独立槽位——请求在发布点同步结算（事件驱动）；EntityCore 的状态到期/计时器回收/脏重算在 0x001 TickEnd 广播点完成（04 §4.0）。

规则：新系统只能追加到所在域的固定位置（顺序即 ABI，改动必须伴随确定性回归全量重跑）。
