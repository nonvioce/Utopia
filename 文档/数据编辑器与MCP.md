# 数据编辑器与 MCP（as-built）

> 状态：**已落地**（2026-11-14）
> 对应需求：`内容需求-总纲.md` §2.5 / 附录 A（E-01–E-10）
> 工程：`Utopia/tools/DataEditor/`（独立解决方案，不并入主 CI）
> 使用说明：`Utopia/tools/DataEditor/README.md`

---

## 1. 结论

- 独立 Avalonia 程序，覆盖 `Utopia/data/` 全部 **40 张逻辑表**（38 个 `ContentDB.TableDirs` 目录 + `constants.json` + `knowledge/fusions.json`）。
- GUI 三栏（表/行/表单）、搜索筛选、引用选择、图标与 `assets/lang` 预览、批量修改、撤销重做、保存前差异、校验面板。
- 城镇蓝图 v1：`towns/*.json` 的 `buildings` 矩形、`npcs` 偏移、`stock/produce/seeds/supplies`；不做完整地图编辑器。
- 内置 MCP：`--mcp` stdio → 命名管道 → GUI；GUI 未开只读；写走 GUI，Schema + SimCore 校验、自动备份、原子替换。
- 11 个 MCP 工具与需求 E-08 一致。
- 只新增 `Utopia/tools/DataEditor/`，**未修改** `Utopia/src/`、`Utopia/data/`、`Utopia.sln`、`tools/ci.ps1`。

---

## 2. 架构

```text
Avalonia GUI (DataEditor.App)
   │  Schema 驱动表单 / 蓝图 / 撤销 / 差异
   ▼
DataEditor.Core
   ├─ Schema（tables.json，GUI 与 MCP 共用）
   ├─ ContentStore（data/ 内存视图；唯一写者）
   ├─ Validation（Schema 校验 + SimCore ContentDB.Load 沙箱）
   ├─ BackupService / AtomicWriter（备份 + 原子替换 + 回滚）
   ├─ Ipc（命名管道 + token + 单实例锁 + 会话文件）
   ├─ Mcp（官方 ModelContextProtocol SDK；11 工具）
   └─ Blueprint（城镇蓝图模型）
   │  ProjectReference
   ▼
SimCore.Content.ContentDB（只读调用，最终内容校验）
```

### 2.1 表形态

| kind | 行为 | 例子 |
|---|---|---|
| `RowFile` | 一文件一行，有句柄 | items / skills / quests |
| `RowFileNoHandle` | 一文件一行，无句柄 | blocks / morality / economy |
| `Singleton` | 单文件对象 | costs / worldgen |
| `Aggregate` | 单文件 + 嵌套行数组 | calendar / market / newspaper / npc_info |
| `ArrayFile` | 数组根 | knowledge/fusions.json |
| `RootReference` | 根文件，ContentDB 不加载 | constants.json（标黄警告） |

### 2.2 Schema 字段

`tables.json` 中每表含：`key/displayName/kind/dir/filePath/idPrefix/handle/fileName/identityField/iconPattern/loadedBySim/groups/fields/collections/variants`。

字段含：`key/label/type/required/group/description/enumRef/refTable/min/max/default/fields/itemFields`。

- 枚举：`SchemaDocument.Enums` 统一维护；`Direction` 的空字符串代表“中立”，与 ContentDB 一致。
- 引用：`Ref/RefArray` 指向表 key；GUI 提供 ID 选择器，校验器提示缺失引用。
- 复杂 DSL（`effects/conditions/tick_effects/use_effects/nodes/loci/stages/scaling/levels` 等）v1 用 JSON 文本编辑器，避免逐原语动态表单爆炸；普通字段仍是标准表单。

---

## 3. 写入管线（唯一入口）

```text
编辑进入内存 → Schema 校验
  → 复制 data/ 到临时目录并应用变更
  → SimCore ContentDB.Load(临时目录)
  → 失败：返回错误，不落盘
  → 成功：备份受影响文件到 tools/DataEditor/.backups/<timestamp>/
  → 同目录临时文件 + File.Move 原子替换
  → 任一失败：用备份回滚
```

- 新建行：ID 后缀只允许 `a-z 0-9 _`；文件名按 Schema 生成；句柄/`block_id/act_type/order` 使用持久化高水位单调追加，删除后不复用；`skills` 与 `passives` 共享 `handlePool: skill_book`。
- 句柄连续性：重复/越界 = Error；空洞 = Warning（兼容统一技能表迁移期在末尾分配新句柄）。
- `constants.json` 当前 ContentDB 不解析：编辑器可改但显示“未接线”警告。
- 迁移期可设置 `UTOPIA_DATAEDITOR_SKIP_SIM_VALIDATION=1` 临时跳过 SimCore 校验；正常使用必须关闭。

---

## 4. MCP 契约

| 工具 | 参数 | 返回/行为 |
|---|---|---|
| `list_tables` | — | 表 key、显示名、kind、目录、行数、ID 前缀、句柄类型、`loaded_by_sim` |
| `get_schema` | `table` | 该表完整 Schema |
| `query_rows` | `table, search, filter_field, filter_value, offset, limit` | 分页行摘要 |
| `get_row` | `table, row_key` | 完整行 JSON + `version` |
| `create_row` | `table, id_suffix, collection, row_json` | 自动 ID/句柄；立即保存 |
| `update_row` | `table, row_key, patch_json, expected_version` | JSON merge patch；可选乐观并发 |
| `delete_row` | `table, row_key, confirm` | `confirm=true` 才执行 |
| `validate` | `table, row_key` | Schema + SimCore 校验结果 |
| `assign_handle` | `table, row_key` | 无 row_key 只读返回下一个；有则写回 |
| `import_table` | `table, content_json, mode, confirm` | merge/replace；replace 需确认 |
| `export_table` | `table` | 行表为数组，聚合表为原始结构 |

`row_key`：文件行为 `id`；聚合/数组嵌套行为 `term:0`、`role:1`，newspaper 的 section 行键是其 key（`market`/`weather`）；聚合根使用 `__root__`。`version` 是**最近一次加载/保存**的文件内容 SHA256，写响应返回保存后的值，用于 `update_row` 并发保护。

---

## 5. IPC 与安全

- GUI 启动获取 `editor.lock` 单实例锁；已有实例时只显示提示窗口。
- 会话文件 `%LOCALAPPDATA%/UtopiaDataEditor/session.json`（Linux `$XDG_STATE_HOME/UtopiaDataEditor/`），含管道名、PID、随机 token、数据目录。MCP 启动时比较 `DataRoot`；不一致时只读并返回 `DATA_ROOT_MISMATCH`，不会把写入落到另一个 checkout。
- 命名管道 `utopia-data-editor-<user>`，仅本机、Windows `CurrentUserOnly`；每条请求带 token，服务端固定时间比较。
- GUI 未启动：MCP 直接读 JSON/Schema；写工具返回 `GUI_NOT_RUNNING`。
- 隔离测试：`UTOPIA_DATAEDITOR_STATE_DIR` 指定独立会话目录。
- 备份保留最近 50 次；`.backups/`、`.state/` 不进入 git。
- IPC 写请求投递到 Avalonia UI 线程；`ExternalChanged` 通知 GUI 刷新表格/行数/表单。

---

## 6. 验收对照（E-01–E-10）

| 编号 | 状态 | 证据 |
|---|---|---|
| E-01 全表覆盖 | ✅ | `--selftest` 列出 40 张逻辑表；items 132 / passives 110 / towns 3 等 |
| E-02 Avalonia + .NET | ✅ | `DataEditor.App` Avalonia 12.1.6，net8.0 |
| E-03 独立工程 | ✅ | `Utopia/tools/DataEditor/DataEditor.sln`，ProjectReference SimCore，不并入主 CI |
| E-04 共享 Schema | ✅ | `schema/tables.json`，GUI/MCP 共用 |
| E-05 三栏 + 搜索/引用/图标/本地化/校验/批量/撤销/差异 | ✅ | `MainWindowViewModel` + `FieldEditorView` + `DiffDialog` |
| E-06 自动 ID/文件名/末尾句柄/冲突校验 | ✅ | `IdGenerator` / `HandleAllocator`；测试覆盖 |
| E-07 城镇蓝图 v1 | ✅ | `BlueprintModel` + `BlueprintCanvas`；测试往返 |
| E-08 MCP 读写完整库 | ✅ | 11 工具 `tools/list` 与 `tools/call` 手工验证 |
| E-09 双模式/管道/未开只读 | ✅ | `McpServerHost` + `IpcServer/IpcClient`；测试覆盖错误 token 与只读拒绝 |
| E-10 校验/备份/原子写/本机 token | ✅ | `ContentStore.Save` + `AtomicWriter` + `BackupService`；测试覆盖非法枚举不落盘与备份保留 |

### 6.1 测试结果（2026-11-14）

- `DataEditor.Tests`：**49 通过 / 0 跳过 / 0 失败**。
- `--selftest`：`tables=40`，`load_errors=0 schema_errors=0 sim_errors=0`。
- MCP 端到端（GUI 运行 + `--mcp` + temp data）：`initialize`、`tools/list`、`validate` 无参、`create_row` 成功；`--data` 与 GUI 不一致时返回 `DATA_ROOT_MISMATCH` 且不写目标目录。
- GUI 启动冒烟：窗口正常创建，无未处理异常。

> SimCore 已恢复可构建；`Store_现有内容SimCore校验通过` 已启用并通过。逐用例 CRUD 仍用 `SkipSimValidation` 只验 Schema/写入管线，产品默认仍强制 SimCore 校验。

---

## 7. 维护

- 新增/修改字段：只改 `schema/tables.json`；GUI、MCP、校验同时生效。`wire` 等新枚举值需同步 Schema。
- 新增表：在 schema 增加 descriptor；若是 ContentDB 新表，需同时改 SimCore `TableDirs`（属于本体改动，另行批次）。
- 新表/新字段文档：按仓库约定同批更新 `数据驱动配置手册.md`（本工具使用说明见 README）。
- 尺寸/重复率：DataEditor 新代码遵守 ≤800 行/函数 ≤80 行；本轮已不再产生重复块。
- SimCore 校验已恢复；`UTOPIA_DATAEDITOR_SKIP_SIM_VALIDATION` 仅保留为极端迁移期开关。

---

## 8. 更新记录

| 日期 | 内容 |
|---|---|
| 2026-11-14 | 初版：Avalonia 数据编辑器、40 表 Schema、三栏 GUI、城镇蓝图、11 个 MCP 工具、IPC/token/备份/原子写、测试与 README |
