# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

按当前操作系统**完整阅读**对应说明后再动手；本文件只是索引与速查，细节以它们为准：

- Windows → [AGENTS_WINDOWS.md](AGENTS_WINDOWS.md)
- Linux → [AGENTS_LINUX.md](AGENTS_LINUX.md)

改动公共规则时，两份平台说明必须同步修改。

## Basic Memory（项目记忆，自动调用）

本项目启用 `basic-memory` 插件（`primaryProject=utopia`）。以下场景**默认自动执行对应技能，不再等用户提醒**：

- **开工/恢复任务**：先 `basic-memory:bm-orient`（或 `bm_search`）读取 `decisions/`、`sessions/` 中与当前任务相关的决策与检查点；旧笔记只作背景，与代码冲突时以代码 + 最新 as-built 为准。
- **做出可复用决策**：用 `basic-memory:bm-decide` 写 `type: decision` 笔记，包含背景、决策、理由、替代方案、后果、影响文件与 git 锚点。
- **一批工作结束/里程碑/交接/关机前**：用 `basic-memory:bm-checkpoint` 记录目标、改动文件、验证证据、阻塞与下一步。
- **用户说“记住/备忘”或出现短小可复用事实**：用 `basic-memory:bm-remember`。
- **写/改任何记忆笔记前**：先应用 `basic-memory:bm-writing` 的写法。
- 放置约定：`sessions/` 检查点、`reflections/` 反思、`decisions/` 决策；其余主题按内容平铺，不建空目录。
- 边界：不写密钥/令牌等敏感信息；不把仓库已有文档整段复制进记忆；不因自动沉淀打断当前任务；只记录长期有价值的事实与决策。

## 硬性约定速查

- 游戏项目在 `Utopia/`，所有 build / test / CI / 生成器命令都从该目录执行。
- Godot 必须是 **4.7.2 mono/.NET**（非 mono 版无法加载 C#）；新增 `.gd` 的 `class_name` 或资源变更后先 `--import`。
- 每批改动结束必须 commit（不提交 `bin/ obj/ .godot/ artifacts/` 与存档），并保持完整 CI 全绿：
  - Windows：`powershell -ExecutionPolicy Bypass -File tools\ci.ps1`
  - Linux：`bash tools/ci.sh`
- 尺寸门禁（CI 第 2 步）：新文件 `.cs` ≤800 / `.gd` ≤500 行、单函数 ≤80；存量超标只许变小，想在超标文件里加功能先搬出去。
- 新代码不得复制已有逻辑；新分支/循环/解析必须有测试，bug 修复必须带回归测试。
- 新增系统/入口/面板前先过 `文档/设计原则-简单规则与涌现.md` 的检查单。
- 内容句柄只增不重排：`data/` 句柄 1 起连续、0 无效，新内容一律分配到末尾（旧存档依赖句柄稳定）。
- 模拟逻辑改动导致确定性哈希漂移时：更新 `tests/SimCore.Tests/Determinism/scripts/baseline.sha256`，并在同目录 `README.md` 记录日期、新哈希、原因，不要静默重录。
- 文档与代码同批更新：新表/字段 → `文档/数据驱动配置手册.md`；新域/事件 → `文档/游戏架构.md`；玩家可见功能 → `文档/已完成功能清单.md`。
- **多设备工作流按平台说明执行**（见 `AGENTS_LINUX.md` / `AGENTS_WINDOWS.md`）。Linux 直接改仓库所在副本，不使用 `~/rsync2nas`；Windows 上禁止 `rsync`、`robocopy /MIR`、`git clean -xdf` 等镜像/批量删除命令；两台设备不要同时执行 git 操作，也不要同时开着同一个 Godot 编辑器。

## 架构速览

```
GDScript 表现层 src/Game/**/*.gd
   ⇅ 只调用公开方法（经 SimHost）
src/Bridge/SimHost.cs（Godot Node：SimCore 宿主、快照、事件、存档、SDF 线程）
   → SimCore（纯 C#，30Hz 确定性模拟）
   → GameCore（纯 C# SDF/插值数学，只读 SimCore 契约）
```

- SimCore 禁 float/double、`System.Random`、`DateTime`、Godot；分数用 `Fp32`（Q16.16），随机用 `RngStream`，时间只来自 tick；`tools/SimCore.Analyzers` 以 Error 强制（SIM0001–0004）。
- `SimCore.Mech` 只能引用 `Infra/Components/Content`；各 `Domain.*` 禁止互相引用，跨域只走事件总线。
- 模拟循环顺序即 ABI：World → Survival → Gathering → AI → Combat → Farm → Breed → Auto → Economy → Morality → Quest → Achievement → TickEnd；新系统只能追加，调整顺序会改变确定性基线。
- 通道：C1 命令 tick 开始统一消费（非法命令丢弃、不崩溃）；C2 快照每 tick 末产出 SoA；C3 事件 tick 末序列化为 JSON 批交给表现层。

当前权威文档：`文档/游戏架构.md`、`文档/实现文档.md`、`文档/已完成功能清单.md`、`文档/数据驱动配置手册.md`；M0–M3 as-built 与旧设计已归档，仅追溯用（见 `文档/归档/README.md`）。实现某功能前若不确定做法，先参考 `向前辈学习/` 中同类游戏的源码。
