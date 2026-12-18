# Funfun 表现层（Godot 4.7.2 .NET）

用 Godot 4 重写游戏的**表现层**：渲染、输入、真实时钟、存档文件 IO、mod 脚本加载入口。
模拟层由其他团队开发，本仓库只持有 `Funfun.Sim.Abstractions` 契约快照；正式
`Funfun.Sim` 实现与基础内容数据尚未交付。

## 现在能跑到什么程度

- Debug 构建注入 `game/dev` 假模拟器，可完整启动农场、点击地块/建筑/动物、推进时间。
- 已接入并按契约回归：52 条命令中的玩法命令全部有 UI 入口；6 条系统/调试命令无 UI
  （`GrantGold / GrantItem / GrantSkill / DiscoverBibleEntry / ScheduleDelayedEvent /
  AppendEventLog`），由 `--smoke` 覆盖。
- headless 自测：`--smoke`（普通 600 tick + 52 命令覆盖）、`--smoke --stress`
  （30×30、64 作物、对象池与查询上限）、`--smoke --soak`（5 万 tick 长跑：场景
  节点/对象池/托管堆/世界查询/动态信号/Timer/通知队列稳定，写 `tools/soak-output.txt`）、
  `--fontcheck`（中文字形 + 三档分辨率
  `1080x1920 / 1170x2532 / 1536x2048` 布局与安全区）、
  `--uiaudit`（整数缩放/尺寸、最近邻纹理、1px 非模糊样式、88 触控热区）、
  `--emptycheck`（空列表内容逐面板校验空态图标/说明/下一步按钮与无工人/无作物引导）。
- mod features：启动读取 `Content.Mods`，只加载 `Type=gdscript` 的包内 `.gd`；
  单功能失败隔离并记日志，非法清单由模拟层整包隔离；无 mod 时零脚本、零行为变化。
- 截图：74 个 `--demo` 场景 + 默认首屏 + 三档分辨率补充（1170x2532 / 1536x2048
  各 main/warehouse）= 79 张，由 CI 的 `screenshots` job 按目标尺寸逐张断言 PNG
  宽高并做 md5 两两去重。
- Release 构建可编译，但正式模拟层未交付时启动会明确报错退出（退出码 2），
  不会偷偷使用 dev 假数据。

## 快速开始

```bash
export DOTNET_ROOT=/opt/data/tools/dotnet9
export PATH="$DOTNET_ROOT:$PATH"
export LD_LIBRARY_PATH=/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu:$LD_LIBRARY_PATH

# Debug（带 dev 假模拟器）
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Debug

# headless 冒烟 / 字形与竖屏 / 压测 / 性能长跑
python3 -I tools/godot.py --headless --path game -- --smoke
python3 -I tools/godot.py --headless --path game -- --fontcheck
python3 -I tools/godot.py --headless --path game -- --uiaudit
python3 -I tools/godot.py --headless --path game -- --emptycheck
python3 -I tools/godot.py --headless --path game -- --smoke --stress
python3 -I tools/godot.py --headless --path game -- --smoke --soak

# 覆盖率 / 像素导入门禁
python3 -I tools/check_command_coverage.py
python3 -I tools/check_demo_coverage.py
python3 -I tools/check_pixel_imports.py
```

桌面运行、截图、Debug/Release 差异与 Android 导出细节见 [`game/RUN.md`](game/RUN.md)。

## 目录

| 路径 | 内容 |
|---|---|
| `docs/` | 模拟层契约文档（只读）与 `待确认.md` |
| `src/Funfun.Sim.Abstractions/` | 契约工程（只读） |
| `game/scripts/App` | 启动、装配、信号连线、存档、headless 自测 |
| `game/scripts/Sim` | `SimHost`：帧序、事件翻译、命令门面 |
| `game/scripts/World` | 地形/地块/作物/实体节点与对象池 |
| `game/scripts/UI` | HUD、面板、安全区与竖屏布局 |
| `game/scripts/Input`、`Camera`、`Assets`、`Audio` | 输入、相机、资源注册、音频 |
| `game/dev` | dev-only 假模拟器与压测内容 |
| `design/` | 设计文档、批次记录、总验收与已知问题 |
| `tools/` | headless 运行封装、DocGen、覆盖率检查 |

## 硬约束

- `docs/**` 与 `src/Funfun.Sim.Abstractions/**` **一行都不能改**；缺字段/事件/命令
  写 `docs/待确认.md`，停下相关分支。
- 表现层零游戏逻辑：数值只调 `sim.Rules.*`，写操作只走 `sim.Execute`，
  按钮可用性只走 `sim.Validate`。
- 场景树 + 节点 + 信号；禁止自建事件总线/静态事件池；Autoload 不存游戏状态。
- Android 竖屏优先，设计分辨率 1080×1920；触屏与鼠标都能操作。
- 素材只用 `素材/` 中的 `Cute_Fantasy*` / Kenney 系列，版权说明见
  `game/assets/ATTRIBUTION.md`。

## 验收与已知问题

- 总验收：[`design/第39批-最终打磨与全量回归.md`](design/第39批-最终打磨与全量回归.md)
- 已知问题：[`design/已知问题.md`](design/已知问题.md)
- 待办池：[`design/待办.md`](design/待办.md)
- 契约缺口：[`docs/待确认.md`](docs/待确认.md)

## CI

`.github/workflows/ci.yml` 三个 job：

1. `build`：Debug + Release(`-warnaserror`) + `--import` + `--smoke` +
   `--smoke --stress` + `--smoke --soak`（master/手动触发）+ `--fontcheck` +
   `--uiaudit` + `--emptycheck` + 像素导入/对比度/覆盖率检查。
2. `screenshots`：xvfb + llvmpipe 逐张截图，1080x1920 基准 + 1170x2532 / 1536x2048
   共 79 张，逐张断言尺寸并 md5 去重。
3. `android`：Debug 演示 APK，断言包名、竖屏、DLL 与中文字体。

当前 APK 是 **Debug 演示包**（dev 假模拟器），不代表正式玩法数值；Release 包等正式
模拟层交付后启用。
