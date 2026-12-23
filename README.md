# Funfun 表现层（Godot 4.7.2 .NET）

用 Godot 4 重写游戏的**表现层**：渲染、输入、真实时钟、存档文件 IO、mod 脚本加载入口。
模拟层由其他团队开发，本仓库只持有 `Funfun.Sim.Abstractions` 契约快照；正式
`Funfun.Sim` 实现与基础内容数据（`crops.json` 等）尚未交付。

## 现在能跑到什么程度

### 玩法与交互（Debug + `game/dev` 假模拟器）

- dev 新档为 **28×30 竖屏地图、初始 64 块耕地 + 3 块待售土地**，09:00 白天开局；地块/作物、
  建筑、动物、工人、游客、采集点、车辆、加工与组合、土地清障、商店、委托、技能、图鉴、
  道具、成长（执照/研究）、城镇（场所/投资）、观光、评鉴、剧情、顾客订单均可操作；
  采集面板支持「全部采集」把当前可采点按内容顺序一次采干。采集面板可按全部/可采/冷却/季节关闭筛选并带筛选空态一键看全部。采集面板支持按名称搜索并带搜索空态一键清除。采集面板可按默认/名称/金币↑/金币↓排序。成长面板可按全部/可买/已完成筛选并带筛选空态一键看全部。成长面板支持按名称搜索并带搜索空态一键清除。成长面板可按默认/名称/费用↑/费用↓排序。城镇面板支持按名称搜索并带搜索空态一键清除。城镇面板可按全部/可做/已完成筛选并带筛选空态一键看全部。城镇面板可按默认/名称/费用↑/费用↓排序。工人面板支持按名称搜索并带搜索空态一键清除。工人面板可按全部/可雇/在岗筛选并带筛选空态一键看全部。工人面板可按默认/名称/力量↑/力量↓排序。观光面板可按全部/未发现/已发现/冷却中筛选并带筛选空态一键看全部。观光面板支持按名称搜索并带搜索空态一键清除。商店（动物）面板支持按名称搜索并带搜索空态一键清除。商店（动物）面板可按全部/可买/不可买筛选并带筛选空态一键看全部。商店（动物）面板可按默认/名称/买价↑/买价↓排序。观光面板可按默认/名称/费用↑/费用↓排序。道具面板可按默认/名称/单价↑/单价↓排序。评鉴面板可按默认/名称/奖励↑/奖励↓排序。评鉴面板支持按名称搜索并带搜索空态一键清除。
- 已接入并按契约回归：**52 条命令**全部在 `--smoke` 覆盖；其中 6 条系统/调试命令无 UI
  （`GrantGold / GrantItem / GrantSkill / DiscoverBibleEntry / ScheduleDelayedEvent /
  AppendEventLog`）。
- **22 个面板/浮层状态**由 `--uiaudit` 逐项打开审计：仓库、种子、道具、建造、系统、天气、
  商店、委托、技能、图鉴、日志、工人、采集、车辆、成长、城镇、观光、评鉴、剧情、Mod、
  续档提示、新手引导；另有 15 个详情浮层（技能/图鉴/城镇/观光/采集/车辆/工人/配方/动物/
  评鉴/委托/建筑/作物/成长/道具）由 `--fontcheck` 校验行数与不越界。
- 仓库支持分类筛选（全部/作物/产物）+ 数量/单价升降序排序（数量↓/数量↑/单价↓/单价↑）+ 名称搜索（占位「搜索名称」+「清除」按钮，搜索空态可一键清除）+ 1/10/全部/滑条卖货；
  地块信息条带可收获/缺水/撂荒状态标签与生长预计；技能稀有度、图鉴分类标签着色；技能商店可切「已习得」查看已拥有技能并看详情，
  已习得列表支持按获得顺序/稀有度↓/名称排序，已习得列表可按名称搜索并带搜索空态清除，已习得列表可按稀有度（全部/普通/稀有/传说）筛选并带稀有度空态复位；
  图鉴按全部/作物/产物分类筛选；图鉴支持按稀有度/稀有度↓/名称排序；图鉴可只看未发现并带筛选空态复位；图鉴支持按名称搜索并带搜索空态一键清除；
  日志可按关键词搜索并与分类叠加，无命中可一键清除搜索。道具面板支持按名称搜索并带搜索空态一键清除。道具面板可按全部/浇水/工量/加价/增产筛选并带筛选空态一键看全部。委托面板支持按名称搜索并带搜索空态一键清除。委托面板可按全部/待接单/已接单筛选并带筛选空态一键看全部。委托面板可按默认/名称/奖励↑/奖励↓排序。
- 快捷操作：长按/连点底栏「播种/浇水/收获」连续作用于同状态地块；长按 0.45s 期间按钮底部有金色进度条反馈，长按蓄力有节拍音、触发有确认音与轻震动（复用「屏幕震动」开关）；顶栏「收/喂/浇」徽标
  一键操作；快捷键 H 收获 / W 浇水 / P 播种 / B 建造 / Esc 关闭 / 空格暂停 / 1-3 速度；
  方向键平移相机、右键拖拽平移、滚轮/双指缩放（第 61 批起 W 让位给浇水）。
- 新手引导：新档首次进入 3 步轻量引导（点地块 → 选种子播种 → 看顶栏/底栏），完成状态存
  `user://settings.json`，老档不弹；常驻 88×88「?」帮助入口；帮助浮层底部可点「重看新手引导」；
  引导带聚光暗化遮罩（高亮外扩 8px 挖空）与高亮脉冲，切步挖空/高亮 0.24s 形变过渡，减少动效开时直接落终态；
  分步进度断点续看（settings v6）与步骤进度点；末步按钮为「开始经营」，切步卡片/进度点淡入，完成后有成功提示（跳过不发）；
  引导正文逐字显示（32 字/秒，减少动效时直接显示全文），逐字显示时有节拍音（每 4 字一声，减少动效/跳过/取消不响），完成后有确认音（跳过不响）；
  打开/切步卡片自下 24px 上滑入场并带轻微过冲，减少动效时直接落位。
- 视觉与氛围：TileMapLayer 地形（草地四变体 / 道路与耕地掩码过渡 / 水面）、四季色调
  0.5s 过渡、雨天湿润与 2s 淡出、雨天地面涟漪、水岸静态高光与波纹、秋季丰收装饰、昼夜/天气色调、
  遮挡淡出、作物弹跳/成熟闪、收获粒子+数量飘字、建造烟尘与轻震、动物产出气泡。
- 音频：Master/SFX/Music 三条总线、主/音效/音乐音量、静音开关、白昼/夜晚循环 BGM
  1s 交叉淡入淡出、雨天环境音；设置存 `user://settings.json`（v6：音量、静音、
  减少动效、屏幕震动、引导完成、引导分步进度）。
- 存档：3 个手动槽位 `slot1..slot3` + 自动档 `slot_auto`；系统面板显示保存时间/金币/
  游戏日期，支持保存、读取、删除；运行期每 300s、切后台、关闭、双击返回时自动存档；
  正常启动若有自动档先弹续档提示（暂停真实时钟）；`.tmp` 原子落盘，损坏档只报错不污染。
  存档文本只由模拟层 `Save()/Load()` 生成/解析，表现层不解析内部结构。
- 暂停：全屏 30% 暗层 +「已暂停」缎带，速度按钮置灰，面板操作不破坏暂停态。
- mod features：启动读取 `Content.Mods`，只加载 `Type=gdscript` 的包内 `.gd`；
  单功能失败隔离并记日志，非法清单由模拟层整包隔离；无 mod 时零脚本、零行为变化。

### headless 自测与门禁

- `--smoke`：600 tick + 52 条命令覆盖 + 存档往返 + 22 面板/空态/样式探针；写
  `tools/test-output.txt`。
- `--smoke --stress`：30×30 地图、64 作物、20 建筑、20 动物、10 工人；断言对象池、
  视图节点不增长、单次刷新世界查询峰值 ≤ 64。
- `--smoke --soak`：5 万 tick 长跑，断言场景节点/8 个对象池/托管堆/查询/动态信号/Timer/
  通知队列稳定；写 `tools/soak-output.txt`。
- `--fontcheck`：中文字形覆盖 + 三档分辨率
  `1080x1920 / 1170x2532 / 1536x2048` 布局、安全区、溢出、15 个详情浮层与引导断言。
- `--uiaudit`：整数缩放/尺寸/位置、最近邻纹理、整数九宫格边距/圆角/无模糊阴影、
  88×88 触控热区，以及色板/描边/图标分组/间距阶梯(0/8/16/24)/字号(20/24/28/32/48)
  一致性检查（当前违规 total=0）。
- `--emptycheck`：空列表内容逐面板校验空态图标/说明/下一步按钮与无工人/无作物引导。
- 门禁脚本：`check_command_coverage.py`（52/52）、`check_demo_coverage.py`
  （79 demos / 84 captures / 84 gate）、`check_pixel_imports.py`、`check_contrast.py`、
  `check_error_text.py`。
- 截图：**79 个 `--demo` 场景 + 默认首屏 + 多分辨率补充**（1170x2532 / 1536x2048 各
  main/warehouse）= **84 张**；CI 的 `screenshots` job 逐张断言 PNG 宽高并做 md5 两两去重。
- Release 构建可编译且 0 warning，但正式模拟层未交付时启动会明确报错退出（退出码 2），
  不会偷偷使用 dev 假数据。

## 快速开始

```bash
export DOTNET_ROOT=/opt/data/tools/dotnet9
export PATH="$DOTNET_ROOT:$PATH"
export LD_LIBRARY_PATH=/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu:$LD_LIBRARY_PATH

# Debug（带 dev 假模拟器）/ Release（不带 dev，-warnaserror 验证 0 warning）
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Debug
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Release -warnaserror

# 导入 + headless 自测
python3 -I tools/godot.py --headless --path game --import
python3 -I tools/godot.py --headless --path game -- --smoke
python3 -I tools/godot.py --headless --path game -- --fontcheck
python3 -I tools/godot.py --headless --path game -- --uiaudit
python3 -I tools/godot.py --headless --path game -- --emptycheck
python3 -I tools/godot.py --headless --path game -- --smoke --stress
python3 -I tools/godot.py --headless --path game -- --smoke --soak

# 覆盖率 / 像素导入 / 对比度 / 错误文案门禁
python3 -I tools/check_command_coverage.py
python3 -I tools/check_demo_coverage.py
python3 -I tools/check_pixel_imports.py
python3 -I tools/check_contrast.py
python3 -I tools/check_error_text.py
```

桌面运行、三档截图、Debug/Release 差异与 Android 导出细节见 [`game/RUN.md`](game/RUN.md)。
架构图（场景树 / 信号流向 / 帧序 / 存档读档）见
[`design/00-总览与分层.md`](design/00-总览与分层.md)。

## 目录

| 路径 | 内容 |
|---|---|
| `docs/` | 模拟层契约文档（只读）与 `待确认.md` |
| `src/Funfun.Sim.Abstractions/` | 契约工程（只读快照） |
| `game/scenes/` | `Main.tscn` 主场景、`ui/Hud.tscn`、`world/*View.tscn` |
| `game/scripts/App` | 启动装配、`Main` partial（Wiring/Actions/Handlers/Selection/QuickActions/Slots/Mods/Demo/Smoke/Soak/UiAudit/FontCheck/EmptyCheck 等）、`SaveService`、`SimulationBootstrap`、`ModFeatureHost` |
| `game/scripts/Sim` | `SimHost`（9 个文件，含 8 个 partial）：帧序、事件翻译、命令门面 `Try*/Can*/Validate*`、错误文案 |
| `game/scripts/World` | `WorldRoot`（7 个文件，含 6 个 partial）、`TerrainView`（TileMapLayer）、各实体层节点与对象池、氛围/色调/水岸/动画特效 |
| `game/scripts/UI` | `Hud`（50 个文件，含 partial）、22 面板/浮层、15 个 `Detail*Panel` 详情浮层、`Kit/` 公共组件、安全区与主题样式 |
| `game/scripts/Input`、`Camera`、`Assets`、`Audio` | 拾取/拖拽/缩放、相机边界与开场、`ResourceCatalog` 资源映射、音频与设置持久化 |
| `game/assets/` | 按需解包素材、字体、主题与 `ATTRIBUTION.md` |
| `game/dev` | dev-only 假模拟器与压测内容（`DevSimulation` 23 个文件 / 22 partial、`DevContent` 5 个 / 4 partial、`DevRules` 6 个 / 5 partial） |
| `design/` | 设计文档、批次记录、视觉规范、待办池 |
| `tools/` | headless 封装、DocGen、像素/对比度/覆盖检查、`*-output.txt` 实测记录 |
| `.github/workflows/ci.yml` | build / screenshots / android 三个 CI job |

## 硬约束

- `docs/**` 与 `src/Funfun.Sim.Abstractions/**` **一行都不能改**；缺字段/事件/命令
  写 `docs/待确认.md`，停下相关分支。
- 表现层零游戏逻辑：数值只调 `sim.Rules.*`，写操作只走 `sim.Execute`，
  按钮可用性只走 `sim.Validate`。
- 场景树 + 节点 + 信号；禁止自建事件总线/静态事件池；无 Autoload，不存游戏状态。
- Android 竖屏优先，设计分辨率 1080×1920，`canvas_items` 拉伸；触屏与鼠标都能操作。
- 素材只用 `素材/` 中的 `Cute_Fantasy*` / Kenney 系列及已记录项（Ninja Adventure CC0
  BGM/雨声待老板确认，Fusion Pixel 中文字体 OFL）；版权与来源见
  `game/assets/ATTRIBUTION.md`。
- 视觉规范：九宫格、间距阶梯 24/16/8、触控热区 ≥88、正文 ≥28、整数缩放/最近邻过滤，
  详见 [`design/42-视觉规范.md`](design/42-视觉规范.md)。

## 设计、验收与待办

- 架构总览与图：[`design/00-总览与分层.md`](design/00-总览与分层.md)
- 视觉规范：[`design/42-视觉规范.md`](design/42-视觉规范.md) /
  [`design/风格审计报告.md`](design/风格审计报告.md)
- 性能长跑与对象池：[`design/63-性能长跑与对象池收口.md`](design/63-性能长跑与对象池收口.md)
- 季节与天气场景表现：[`design/66-季节与天气场景表现.md`](design/66-季节与天气场景表现.md)
- 待办与未做边界：[`design/待办.md`](design/待办.md)
- 契约缺口与待老板确认：[`docs/待确认.md`](docs/待确认.md)

## CI

`.github/workflows/ci.yml` 三个 job：

1. `build`：Debug + Release(`-warnaserror`) + `--import` + `--smoke` +
   `--smoke --stress` + `--smoke --soak`（master/手动触发）+ `--fontcheck` +
   `--uiaudit` + `--emptycheck` + 像素导入 / 对比度 / 命令覆盖 / 演示覆盖 / 错误文案检查。
2. `screenshots`（master/手动触发）：xvfb + llvmpipe 逐张截图 84 张
   （1080x1920 基准 80 + 1170x2532 2 + 1536x2048 2），逐张断言尺寸并 md5 两两去重。
3. `android`（master/手动触发）：构建 Debug + ExportDebug，导出 Debug 演示 APK，
   断言包名、版本、竖屏、`Funfun.Game.dll` / `Funfun.Game.DevSim.dll` /
   `Funfun.Sim.Abstractions.dll` 与中文字体。

当前 APK 是 **Debug 演示包**（dev 假模拟器），不代表正式玩法数值；Release 包等正式
模拟层交付后启用。
