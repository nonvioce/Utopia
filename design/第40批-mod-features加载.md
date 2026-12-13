# 第 40 批 · mod features 加载（白名单）

> 目标：启动时读取 `IContent.Mods` 的 features，只允许白名单类型（`gdscript`）
> 加载包内脚本；单个功能失败只隔离它自己并记日志；无 mod 时零行为变化。
> 契约零改动，不承诺沙箱。

## 1. 契约依据

- `docs/02-宿主接口.md` §5：`content.Content!.Mods` 是已加载 mod；`ModFeatureInfo`
  是上层 UI 扩展点；脚本路径 = `Path.Combine(mod.PackageDirectory, feature.ScriptPath)`；
  `Type` 原样透传，由上层决定怎么加载；`ConfigJson` 原样 JSON。
- `docs/06-数据格式.md` §5.2–5.3：`mod.json` 的 `features[]`（`id` / `type` / `title` /
  `order` / `script` / `config`）；`script` 为空回退顶层 `script`。
- `docs/06-数据格式.md` §5.10：清单非法、id 冲突等整包隔离，只进 `ModLog`；
  mod 问题绝不让游戏启动失败。
- 契约只给清单与路径，**执行方式由上层决定**：本批只做 `gdscript` 白名单，
  不执行 C# / 原生库 / 声明式 ECS 系统（后者仍由模拟层按 `ModSystems` 执行）。

## 2. 分层与职责

```
Main（装配）
  ├─ SetupModsRoot：选择 modsRoot（正常 user://mods / --demo=mods user://mods_demo）
  ├─ SimulationBootstrap.TryCreate(modsRoot) ──► 模拟层扫描 mod.json
  │     └─ ContentLoadResult.ModLog（隔离与合并日志）
  ├─ ModFeatureHost（本批新增节点）
  │     ├─ 读 IContent.Mods[].Features
  │     ├─ 白名单过滤 Type
  │     ├─ 路径校验 + ResourceLoader 加载 .gd
  │     ├─ 实例化为 Node → 挂到 Mods/Scripts
  │     └─ 逐功能 try/catch，失败写条目 + GD.PushWarning
  └─ Hud.Mods：只读 ModFeatureHost 的状态，展示 mod / feature / 隔离日志
```

### 2.1 dev 假模拟器的临时扫描器（`game/dev/DevMods.cs`）

正式模拟层尚未交付；为了让本批可运行、可自测，dev 假模拟器按 §5.10 的
**最小子集**扫描 `modsRoot`：

- 读取每个子目录的 `mod.json`，校验必填字段与 features 形状；
- 非法 JSON / 缺必填字段 / feature id 重复 / 同 id 多包 → 整包隔离，只写 `ModLog`；
- 合并基础 dev 内容后由 `DevContent.Mods` 暴露。

**明确边界**：dev 扫描器不做依赖版本求解、`load_after` 拓扑、ECS 交叉引用、
补丁字段校验；这些属于正式模拟层职责。表现层不依赖 dev 扫描器，只依赖
`IContent.Mods` 契约。

## 3. ModFeatureHost

### 3.1 节点与场景树

```
Main
└─ Mods (ModFeatureHost)
   └─ Scripts (Node)   ← 实例化后的 mod 脚本节点挂在这里
```

节点永远存在；无 mod 时 `Scripts` 子节点数为 0。

### 3.2 白名单

- 允许：`Type == "gdscript"`（大小写不敏感），且脚本扩展名必须是 `.gd`。
- 跳过：其他 `Type`（记 `跳过` 条目，不加载、不报错）。
- 防御性校验：`ScriptPath` 必须是包内相对路径，规范化后不得越出 mod 包目录；
  越界 / 空路径 / 文件不存在 / 资源不是 `GDScript` / 实例不是 `Node` → 该功能
  记 `失败`，继续处理下一个功能。
- 每个脚本实例挂 meta：`mod_id`、`mod_feature_id`、`mod_feature_type`、
  `mod_script_path`、`mod_config_json`，作为脚本读取配置的唯一入口。
- `ConfigJson` 原样透传，不解析。

### 3.3 信号

| 信号 | 参数 | 发出者 | 接收者 |
|---|---|---|---|
| `ScanCompleted` | `(int mods, int features, int loaded)` | `ModFeatureHost` | `Hud.Mods`（刷新面板） |

`Hud` 的系统菜单 `ModsButton` 仍走既有的节点信号模式：
`ModsRequested` → `Main` 调 `_hud.OpenMods()`；不新增事件总线。

### 3.4 幂等

`Bind` 用 `内容指纹 + modsRoot` 生成签名；同一内容重复 Bind（读档重绑）不重复
实例化脚本，避免读档后脚本叠两份。

## 4. UI

系统面板新增第 13 个入口「Mod」；打开独立的 `ModsOverlay`：

- 摘要：`Mod N · 功能 M · 已加载 X · 跳过 Y · 失败 Z`
- 每个 mod 一行：`id · 名称 v版本 · api`
- 每条功能一行：`[已加载/跳过/失败] 标题 · type`
- 模拟层 `ModLog` 每行：`[隔离] …`
- 底部提示：白名单范围与「不做沙箱」边界。
- 无 mod 时显示空状态，不弹通知、不改游戏画面。

## 5. 启动与演示

| 场景 | modsRoot | 行为 |
|---|---|---|
| 正常启动 | `user://mods` | 扫描；无目录/空目录 → 零 mod、零脚本 |
| `--demo=mods` | `user://mods_demo` | 写入 3 个演示包（1 正常 / 1 非白名单+缺脚本 / 1 非法清单），打开 Mods 面板 |
| `--smoke` | `user://mods_smoke` | 写入同一组 smoke 包，供断言 |
| `--stress` | 不传 modsRoot | 保持压测基线，mods 为空 |

演示包只由本批的 `ModDemoSeeder` 写入，不进入仓库；smoke 用独立目录，
不污染 `user://mods`。

## 6. 测试与验收

### 6.1 smoke

- `Content.Mods.Count == 2`（good + types），非法清单包不在其中；
- `ModLog` 包含非法包目录名的隔离记录；
- `ModFeatureHost`：`FeatureCount=3 / Loaded=1 / Skipped=1 / Failed=1`，
  `Scripts` 子节点数 = 1；
- 脚本 `_ready` 设置 `mod_feature_ready=true`，并读到 `mod_config_json`；
- Mods 面板可开合、行数 > 0、摘要包含 mod/已加载计数；
- 上述全部通过才计入 `result=PASS`。

### 6.2 截图

- `--demo=mods` 产出 `mods.png`：摘要、2 个 mod、3 条功能状态、1 条隔离日志同帧可见。

### 6.3 布局 / 门禁

- `--fontcheck`：系统面板第 13 个按钮在面板内；Mods 面板与关闭按钮在竖屏内；
  新增中文文案加入字形样本。
- `tools/check_demo_coverage.py`：`mods` case 与 CI capture 一一对应；
  screenshots 去重门禁包含 `mods`。

## 7. 已知边界 / 未做

- **不做沙箱**：GDScript 在本进程内执行，可访问 Godot API 与 `user://`；
  白名单只限制「哪些包内脚本会被加载」，不是权限隔离。
- **Android 运行期 .gd 加载未在真机验证**：桌面/CI headless 已实测可加载
  `user://` 下的 `.gd`；导出包的脚本加载能力需在 Android 真机确认。
- dev 扫描器不实现完整 §5.10（依赖/拓扑/ECS/补丁）；正式模拟层交付后
  表现层无需改动。
- 不执行 `ModSystems`（声明式 ECS 系统属于模拟层）；不加载 C# / 原生库 / 其他脚本类型。
- 不做 mod 热重载、启用/禁用开关、脚本权限声明。
