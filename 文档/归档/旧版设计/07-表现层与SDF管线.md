# 07 · 表现层与 SDF 管线

> **M1 已切换为 GDScript 表现层（2026-10-24）**：`src/Game/<layer>/*.gd`（main/world/entities/ui/input/audio/shared/assets）承载视图/HUD/输入/音频/相机；C# 仅保留 `src/Bridge/SimHost.cs`（Scenes §7.2 的 SimBridge 展开）与 `src/GameCore` SDF 数学。实现与偏差见 `../归档/里程碑历史/M1实现文档.md`；M0 C# 基线见 `../归档/里程碑历史/M0表现层实现文档.md`。
>
> **阶段 1 已接入统一资产层（2026-11-02）**：表现层资产访问统一走 `AssetManager`（逻辑键见 `src/Game/assets/AssetKeys.gd`）；资源包只替换 `assets/`，`data/` 不可换。设计见 `../表现层重构与资源包系统设计.md`。
>
> v0.3 同步（2026-10-23）：ADR-0011 修订——shader 边缘融合（仅自然地形，摆放方块按编辑掩码硬边）；悬停格高亮零资产覆盖层；输入设备无关 + UI 焦点导航（ADR-0016）。

GDScript 表现层（架构 ADR-0001：迭代速度）+ SDF 渲染管线（ADR-0011：美术最小原则）。表现层只能读快照、发命令（ADR-0003 命令边界）。

## 7.1 场景树

```
Main (Node, main/Main.gd)
├── SimBridge            (C# SimHost)               ← SimCore 宿主、快照/事件/存档/SDF
├── WorldView            (Node2D, world/WorldView.gd)
│   ├── DecorLayer       (Node2D)                   ← 采集物批量绘制
│   └── HoverHighlight   (Node2D, world/HoverLayer.gd) ← 悬停格高亮（代码绘制，零资产）
├── CropsView            (Node2D, entities/)        ← 作物生长阶段
├── EggsView             (Node2D, entities/)
├── MachinesView         (Node2D, entities/)
├── GroundItemsView      (Node2D, entities/)
├── EntitiesView         (Node2D, entities/)        ← 实体插值/血条/动画
├── Lighting             (Node, world/)             ← 昼夜环境色 + 篝火/逻辑灯
├── VfxLayer             (Node2D, world/)           ← 飘字/特效
├── ColorGrade           (Node → CanvasLayer 1)     ← 世界提亮/提饱和
├── WeatherLayer         (CanvasLayer 1) → Weather  ← 雨/雪/风暴粒子
├── Camera               (Camera2D, world/)
├── Audio                (Node, audio/AudioDirector.gd)
├── UI                   (CanvasLayer 2) → Hud
├── InputRouter          (Node, input/InputRouter.gd)
└── MainMenu             (Control, ui/MainMenu.gd)
```

> 资产访问统一走静态叶子 `assets/AssetManager`（逻辑键见 `assets/AssetKeys.gd`，资源包见 §7.9）；`AssetManager` 不是节点、也不是 autoload。

主循环：`_process → InputRouter → SimBridge.EnqueueCommand(...) → SimBridge.Tick(预算) → 读脏列表 → EntitiesView 插值更新 → WorldView 提交 SDF 纹理`。

## 7.2 SimViewBridge（01 §1.9 的运行时展开）

```csharp
public partial class SimViewBridge : Node {
    public void EnqueueCommand(int type, uint actor, int a, int b, string payloadJson);
    public void Tick(float frameDelta);          // 累积器：到 1/30s 就跑 1 个 SimCore tick（追赶上限 5）
    public int[] DrainDirtyEntities();           // 本 tick 脏槽位
    public int[] DrainAddedRemoved();            // 正=新增槽位 负=移除
    public int[] GetIds(); public int[] GetPos(); public int[] GetHpMp();
    public int[] GetStatHash(); public int[] GetFlags(); public int[] GetAnim();
    public string DrainEvents();                 // C3 JSON 批
    public void SaveGame(int slot); public void LoadGame(int slot);
}
```

- **帧率解耦**：渲染 60FPS 跑 2 帧、模拟 30Hz 跑 1 tick；`Tick()` 内部累积器追赶（掉帧时最多补 5 tick，再多直接跳变并清空命令队列防指令风暴）。
- **实体视图**：EntitiesView 按脏列表更新对应精灵；`pos(t) = lerp(prev, curr, α)`（01 §1.6）；stat_hash 变化 → 重读详情；anim hash → 动画状态机切换；新增/移除 → 池化创建/回收。
- **安全**：表现层崩溃（GDScript 异常）不影响 SimCore——快照是拷贝，下一帧重读即可。

## 7.3 命令编码表（InputRouter → C1）

| 输入 | 命令 |
|---|---|
| WASD 按住 | MoveTo（方向枚举 ×16，01 §1.5） |
| 鼠标右键地面 | MoveTo（格坐标） |
| 鼠标左键敌方 | BasicAttack（相邻；不自动追击） |
| Q/E/R/F | CastSkill（槽 0-3 + 方向/目标） |
| 1–9 / 十字键左右 | 选择快捷栏（HUD 高亮 + 选中名称；不解锁物品） |
| 左键采集物 | Gather（格 + 选中工具；0 = 徒手，AI 用 0xFFFF 自动最优） |
| 左键玩家方块 | RemoveBlock（需选中工具） |
| 左键成熟作物 | Harvest |
| 右键 NPC/物件 | Interact / TalkTo / Tame（需选中捕兽网） |
| 右键选中方块 | PlaceBlock（格 + JSON：方块/朝向） |
| 右键选中种子 | PlantRequest |
| 右键地块 + 选中浇水壶/肥料/农药 | Water / Fertilize / Pesticide |
| 右键选中食物/药物/书 | UseItem |
| 背包 Shift+左键 | SwapSlots（放入当前快捷栏格） |
| 背包界面操作 | Equip / Craft / TradeAction（界面命令） |
| 繁殖场交互 | BreedRequest（双亲 + 材料 JSON） |
| 小队面板 | SquadOrder |

规则：InputRouter 只做"输入 → 意图"翻译，不做任何合法性判断（合法性是模拟层的职责，架构 6.5）；UI 打开时输入路由到 UI 而非世界。**设备无关（v0.3 ADR-0016）：键鼠与手柄统一映射为同一套命令（01 §1.5），手柄完整适配（瞄准辅助/环形菜单/按键提示）M2 实现；M2 前 UI 焦点导航纪律先行。**

## 7.4 C3 事件消费

`DrainEvents()` 返回 JSON 批：`[{"t":"EntityDamaged","s":12,"tg":7,"v":"3.5","p":null}, ...]`。

| 消费方 | 处理 |
|---|---|
| VfxLayer | 飘字（伤害/治疗/暴击颜色）、受击闪烁、死亡消散——对象池，同屏 ≤200 |
| Audio | 命中/施法/拾取/升级音效——事件驱动，去重（同 tick 同类型合并） |
| UI | 任务进度提示、道德值变化提示、知识解锁弹窗 |
| TerrainLayer | TerrainChanged（0x118）→ 标记 SDF 脏区块（01 §1.7 设计） |

有界保护：批 >200 条截断 + 计数（01 §1.7）；VFX 优先级（死亡 > 暴击 > 普攻）保底 60 FPS。

## 7.5 SDF 渲染管线（架构 ADR-0011 实现）

### 管线流程与数据结构

```
区块地形数据（SimCore 快照：32×32 TerrainId 掩码）
  → SdfJob { ChunkPos pos; byte[] terrainMask; }        （C7 工作线程队列）
  → 8SSEDT 计算 → 结果 byte[4096]：每格 4B
       R = 最近地形类型 u8    G = 最近距离 u8（0-255 量化）
       B = 次近地形类型 u8    A = 次近距离 u8
  → 线程安全队列回投主线程
  → Image.CreateFromData(32, 32, RGBA8) → ImageTexture → shader uniform 更新
  → 同区块上传 32×32 u8「编辑掩码」（玩家改动过的格=1：硬边渲染、不参与融合；读档由 Region 差异重建，v0.3）
  → 区块编辑 → 脏标记 + 防抖（3 tick 无新编辑才重算，架构 5.4）
```

- 内存：4096B/区块 × 加载半径内 ~300 区块 ≈ 1.2MB 显存，可忽略。
- 主线程零阻塞（架构 QA-PERF-005）；工作线程纯数学，不触 Godot API（01 §1.1 约束）。

### 8SSEDT 伪代码（SdfField.cs，纯 C#）

```
输入: mask[32*32]（TerrainId）
对每种地形 t：
  f[cell] = (mask==t) ? 0 : MAX
  f = Sweep(f)            // 8SSEDT：正反两轮 4 方向扫描，平方欧氏距离
  for cell: 若 f[cell] < best1 → 更新 top-2（类型 t + 距离）
输出: top2[cell] → (type1, dist1, type2, dist2) 量化 u8（距离√后取整，0-255 饱和）
```

- 确定性：纯整数运算，同输入 bit 级同输出（同存档同画面，录屏/联机客户端一致性）。
- 单测黄金样本：暴力 BFS 距离场对照，随机 100 组掩码断言一致（架构 ADR-0011 验证方式）。

### Shader 伪代码（CanvasItem shader，Godot 4）

```glsl
// v0.3（ADR-0011 修订）：自然地形窄带软融合；摆放方块硬边渲染（BlockLayer 覆盖其上）
vec4 sdf = texture(sdf_tex, cell_uv);
float d1 = sdf.g, d2 = sdf.a;
vec4 tile_a = sample_tile_atlas(sdf.r, cell_uv, tile_subcoord);
vec4 tile_b = sample_tile_atlas(sdf.b, cell_uv, tile_subcoord);
float w = smoothstep(0.0, blend_radius, d2 - d1);   // 窄带融合权重（blend_radius ≈ 2-4px 可配）
vec4 color = mix(tile_a, tile_b, w);
color = apply_palette(color, biome_lut);            // 调色板换色【暂定】
if (texture(edit_mask, cell_uv).r > 0.5) color = hard_edge_sample(cell_uv); // 编辑格：硬边采样不融合
```

- 同地形格子无缝由窄带软融合实现（v0.3 已确认，取代"像素量化 + 抖动"——抖动降级为纹理层可选润色）；地形内部与角色/摆放方块保持像素风硬边（架构 1.4 收窄后的非目标）。
- 悬停高亮（v0.3）：HoverHighlight 按鼠标所在格绘制高亮边界（细亮线框 + 微填充，样式入 UI 主题配置）——CanvasItem shader/线框绘制，零资产；模拟层不感知。

## 7.6 群系视觉【暂定，选购素材时最终确认】

- 一套基础地形贴图（atlas）+ 每群系调色板 LUT（`palette_lut` 字段，05 §5.2 biomes）；
- 群系边界：低频噪声扰动（阈值弯曲边界形状，有机锯齿），shader 内以区块级噪声纹理实现；
- 特色贴图 ≤10 张/群系（decor 层）；
- 明确不做：跨群系调色板渐变混合（像素风下易脏，架构 ADR-0011）。

## 7.7 UI 状态机（GdUnit4 测试目标）

| 界面 | 状态 | 测试要点 |
|---|---|---|
| HUD | 常规/战斗/建造模式/濒死提示 | 血蓝条数据绑定、模式互斥 |
| InventoryPanel | 列表/详情/拖拽/分割堆叠 | 拖拽状态转移、容量边界 |
| CraftPanel | 目录/配方详情/制作队列 | 知识未解锁置灰 |
| QuestLog | 列表/详情/追踪 | 任务状态刷新 |
| DialoguePanel | 打字机/选项/结束 | 选项→C1 TalkTo/QuestChoice |
| DirectionPanel | 六方向进度/融合解锁提示（v0.3） | 进度绑定（C2 事件驱动）、解锁弹窗 |

规则：UI 状态机只改表现状态 + 发命令；游戏逻辑结果永远等模拟层事件回传（UI 乐观更新禁止——防止与模拟层不一致，配合 QA-MAINT 类测试）。**全部界面焦点导航可达（默认焦点/方向键/确认取消，ADR-0016）——手柄 M2 完整适配前即保持此纪律。**

## 7.8 音频

- 事件驱动：C3 事件 → 音效表（`data/audio_map` 可后续加）；同 tick 同类型音效合并去重（上限 8 并发）；
- 环境音：群系/昼夜/天气由 WorldView 按状态轮询（低频，1Hz）；
- 音乐：按阶段/战斗状态切换（表现层状态机，不涉及模拟层）。

## 7.9 资产访问与资源包（阶段 1）

- 所有 `res://assets` 硬编码路径已收口到 `src/Game/assets/ResourcePackManager.gd` 的默认包映射；消费者只写逻辑键（`AssetKeys.gd`）。
- `AssetManager`：`texture / audio_stream / font / meta` + 缓存；条目级覆盖用 `override_texture`（采集物/作物/UI）。
- 资源包：`user://packs/<id>/`（目录）或 zip；`pack.json` 声明 `format_version/name/description/icon`；目录镜像键空间，缺键回退默认。
- 优先级：用户启用顺序（靠上优先）→ 默认 `res://assets`；启动选定、重启生效；`user://settings.json` 存 `resource_packs` 顺序。
- 安全边界：`data/` 与存档不参与；`entity/player_sprites` 句柄映射默认只读（设计 C2）。
