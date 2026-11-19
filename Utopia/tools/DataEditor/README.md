# Utopia 数据编辑器（DataEditor）

独立 Avalonia 桌面工具：可视化编辑 `Utopia/data/` 的全部内容表，并内置 MCP 服务器让 AI 客户端读写内容库。工程按 `文档/内容需求-总纲.md` 附录 A 实现，**不修改 Utopia 本体源码**，也不并入主 CI。

## 快速开始

从 `Utopia/` 执行（输出落在 `Utopia/artifacts/`，已被 `.gitignore` 忽略）：

```bat
cd Utopia

:: 构建（输出重定向到 artifacts，避免写 src/SimCore/bin|obj）
dotnet build tools\DataEditor\DataEditor.sln --artifacts-path artifacts\dataeditor

:: 无窗口冒烟：加载 Schema/全库并跑校验
dotnet artifacts\dataeditor\bin\DataEditor.App\debug\DataEditor.App.dll --selftest --data data

:: 启动 GUI
dotnet artifacts\dataeditor\bin\DataEditor.App\debug\DataEditor.App.dll --data data
```

GUI 默认从当前目录与程序目录向上查找 `data/items` 与 `tools/DataEditor/schema/tables.json`；也可显式指定：

```bat
--data <data 目录> --schema <tables.json 路径>
```

> 若另一 agent 正在改 SimCore，源码可能暂时无法编译。此时可先用上一份可用的
> `artifacts/dataeditor/bin/SimCore/debug/SimCore.dll` 只验证本工具：
> `dotnet build ... -p:BuildProjectReferences=false`。等 SimCore 构建恢复后，
> 正常构建即可。

## 目录

```text
DataEditor/
├─ schema/tables.json          # 手写共享 Schema（GUI 与 MCP 共用）
├─ DataEditor.Core/            # Schema、ContentStore、校验、IPC、MCP、蓝图模型
├─ DataEditor.App/             # Avalonia GUI、`--mcp` stdio 入口、蓝图画布
├─ DataEditor.Tests/           # 49 个测试
└─ .state/watermarks.json      # 句柄/特殊 ID 高水位（自动生成，不进 git）
```

## GUI

- 三栏：表列表 / 行表格 / 字段表单；顶部工具栏、底部校验面板。
- 搜索表、搜索行（ID/中文名/内容）；引用字段可直接输入或从右侧选择。
- 图标预览（`assets/icons/items/*.png`）与 `assets/lang` 中文名预览。
- 新建行自动生成 ID/文件名；句柄与 `block_id/act_type/order` 在表末尾单调追加，删除后不复用（高水位持久化到 `.state/watermarks.json`）。
- `id`、`handle`、集合 identity（`term/key/role`）只读；句柄只能通过 MCP `assign_handle` 修改。
- 字段编辑即时进入内存；`Ctrl+Z/Y` 撤销重做；批量修改作为一次撤销事务。
- 保存前显示文件差异，随后执行 Schema 校验 → SimCore `ContentDB.Load` → 外部文件变化检测 → 自动备份 → 原子替换；失败不落盘。
- 聚合表（calendar/market/newspaper/npc_info）行列表顶部有 `__root__` 根行，可编辑 `forecast_noise` 等根字段。
- `towns` 行可打开城镇蓝图：拖动/缩放建筑矩形、放置 NPC、编辑 stock/produce/seeds/supplies；撤销按步回退，保存走差异预览，关闭有未保存提示。

## MCP

同一程序双模式：默认 GUI；`--mcp` 走 stdio，通过命名管道转发给 GUI。GUI 未启动或 `--data` 与 GUI 数据根不一致时只读。

```bat
dotnet artifacts\dataeditor\bin\DataEditor.App\debug\DataEditor.App.dll --mcp --data Utopia\data
```

Claude Code 注册示例（按本机路径调整）：

```bat
claude mcp add utopia-data-editor -- dotnet "C:\Users\Administrator\Desktop\游戏制作漫漫长路\Utopia\artifacts\dataeditor\bin\DataEditor.App\debug\DataEditor.App.dll" --mcp --data "C:\Users\Administrator\Desktop\游戏制作漫漫长路\Utopia\data"
```

工具列表（11 个）：`list_tables`、`get_schema`、`query_rows`、`get_row`、`create_row`、`update_row`、`delete_row`、`validate`、`assign_handle`、`import_table`、`export_table`。

- 写工具（create/update/delete/import）必须 GUI 运行且 `--data` 与 GUI 一致，否则返回 `GUI_NOT_RUNNING` / `DATA_ROOT_MISMATCH`。
- `delete_row` 与 `import_table(mode=replace)` 必须 `confirm=true`。
- 写入只保存本次触达的文件，不会顺手保存 GUI 未保存修改；失败会恢复该表内存快照。
- 导入/导出保留已有 `handle`、`block_id`、`act_type`、`order`；replace 不再重排稳定 ID。
- `validate` 无参校验全库；只传 `table` 校验整表。
- `get_row/update_row` 支持聚合根：`row_key="__root__"`；嵌套行键如 `term:0`、`role:1`，newspaper 的 section 行键就是 `market`/`weather`。
- 写响应里的 `version` 是保存后的文件哈希，可直接用于下一次 `expected_version`。

## Schema 维护

`schema/tables.json` 是唯一字段来源。每张表包含 `kind`、目录/文件、ID 前缀、句柄类型/池、字段列表、枚举与引用目标。表形态：

| kind | 用途 |
|---|---|
| `RowFile` / `RowFileNoHandle` | 一文件一行 |
| `Singleton` / `RootReference` | 单文件对象 |
| `Aggregate` | 单文件 + 嵌套行数组（calendar/market/newspaper/npc_info） |
| `ArrayFile` | 数组根（knowledge/fusions.json） |

字段类型：`String`、`Int`、`Fp32`、`Bool`、`Enum`、`EnumArray`、`Ref`、`RefArray`、`StringArray`、`IntArray`、`Object`、`ObjectArray`、`Json`。效果/条件 DSL 在 v1 用 JSON 文本编辑器承载，普通字段仍是标准表单。

覆盖 40 张逻辑表：38 个 `ContentDB.TableDirs` 目录 + `constants.json`（参考表，ContentDB 不加载）+ `knowledge/fusions.json`（数组表）。`skills` 与 `passives` 通过 `handlePool: "skill_book"` 共享句柄池。

## 安全与并发

- GUI 单实例锁；同一时间只有一个写者；IPC 写请求投递到 Avalonia UI 线程执行。
- 会话目录默认 `%LOCALAPPDATA%/UtopiaDataEditor/`（Linux `$XDG_STATE_HOME/UtopiaDataEditor/`）。
- 命名管道仅本机、当前用户；每条请求带随机 token，服务端固定时间比较。
- 测试/隔离可用 `UTOPIA_DATAEDITOR_STATE_DIR` 指定独立会话目录。
- 写入前备份到 `tools/DataEditor/.backups/<timestamp>/`，保留最近 50 次；回滚逐文件尽力执行并报告失败路径。
- 保存前比较磁盘文件哈希与加载基线，外部改动会中止保存并提示重新加载。
- 迁移期可临时设置 `UTOPIA_DATAEDITOR_SKIP_SIM_VALIDATION=1` 跳过 SimCore 校验；**正常使用不要设置**。

## 测试与验收

从 `Utopia/`：

```bat
dotnet build tools\DataEditor\DataEditor.sln --artifacts-path artifacts\dataeditor
dotnet test  tools\DataEditor\DataEditor.Tests\DataEditor.Tests.csproj --artifacts-path artifacts\dataeditor
```

覆盖：Schema 加载、全库加载、SimCore 内容校验、行 CRUD、句柄末尾分配/高水位/共享池、非法枚举拒绝、外部修改拒绝、备份/回滚、聚合/数组、导入导出稳定 ID、IPC 握手/错误 token、GUI 只读后端拒绝写、MCP 写入 version、蓝图往返/未知字段、ViewModel 搜索/编辑/撤销/批量。
