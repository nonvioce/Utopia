# RUN · 本机运行与自测

> 本机环境：Debian 13 / aarch64，Godot 4.7.2 mono，.NET SDK 9.0.100。
> 所有命令都在仓库根目录执行。

## 1. 环境变量

`dotnet` 在本机需要 ICU；Godot 需要 `DOTNET_ROOT` 才能找到 .NET 9 运行时。

```bash
export DOTNET_ROOT=/opt/data/tools/dotnet9
export PATH="$DOTNET_ROOT:$PATH"
export LD_LIBRARY_PATH=/opt/data/tools/icu/root/usr/lib/aarch64-linux-gnu:$LD_LIBRARY_PATH
```

仓库里的 `tools/dotnet9.py`、`tools/dotnet9.sh`、`tools/godot.py` 已经封装了这些变量，
下面的命令也可以直接改用封装脚本。

## 2. 编译

Godot 的 .NET 导出插件要求 `project.godot` 同目录有解决方案文件，否则拒绝
`dotnet publish`（APK 里就不会有 .dll）。所以统一走 `Funfun.Game.sln`：

```bash
# Debug：引用 game/dev 假模拟器
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Debug

# Release：不引用 dev 假模拟器（CI 口径：warnings are errors）
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Release -warnaserror

# ExportDebug：Android 导出插件实际 publish 用的配置（同样带 DevSim）
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c ExportDebug
```

契约工程单独编译：

```bash
python3 -I tools/dotnet9.py build src/Funfun.Sim.Abstractions/Funfun.Sim.Abstractions.csproj -c Release
```

## 3. 运行（编辑器 / 桌面）

```bash
# 打开编辑器
python3 -I tools/godot.py -e --path game

# 直接运行主场景
python3 -I tools/godot.py --path game
```

本机没有显示环境时只能用 `--headless`，见下一节。

## 4. headless 自测

```bash
# 资源导入检查
python3 -I tools/godot.py --headless --path game --import

# 600 tick 冒烟；退出码 0 = 通过
python3 -I tools/godot.py --headless --path game -- --smoke
```

`--smoke` 会：

1. 通过 `SimulationBootstrap` 创建模拟（Debug 用 dev 假模拟器）。
2. 断言 dev 新档从 **09:00 白天**开始。
3. 固定步推进 600 tick（不等待真实时间）。
4. 校验地形节点数/图块数、地块数/地块节点数、作物精灵数、建筑数、动物数、
   工人数、游客数、动画/阴影数、成熟地块数、仓库摞数；再推进到 20:00 校验夜晚色调，
   打开仓库/种子/操作面板并压入 3 条通知，校验面板切换与队列不丢；
   在仓库选中番茄，先用 1/10/全部 预设与滑条设成 N 点「卖出」，再卖余量，
   校验库存减少 N、金币增量等于 `Rules.Price.SellValue` 之和；
   打开天气/季节详情，校验本周/下周/当季作物与 `Calendar`/`WeatherWeeks`/
   `Rules.Crops.IsPlantable` 一致后关闭。
5. 建筑/动物交互：点击加工坊任意占地格命中、面板出现、开工后进度 >0；
   点击鸡命中、喂食后饥饿数下降；再点地块时动物/建筑选中让位。
6. 建造模式：面板行数 = `Content.Buildings.Count`；点建筑行后放置高亮 >0；
   放一栋建筑扣 `BuildCost`、模拟层与世界层各 +1；拆除后还原；铺路/拆路后
   `RoadCount` 与金币还原；失败码为 `NoBuildingAtCell` / `NotARoad`。
7. 土地购买/清障：土地区行数 = `Content.LandParcels.Count`；买下第一块后
   模拟层 `Soil` 与世界地块节点各 +1、金币 -`Cost`；带山石的地 `Validate` =
   `ObstacleInTheWay`；清障后 `ObstacleState.Cleared` 为真、山石节点归零、金币
   -`ClearCost`；失败码为 `AlreadyPurchased` / `AlreadyCleared` / `NoObstacle` /
   `PreviousPlotMissing`；存档往返保留已购地块与已清障状态。
8. mod features：在 `user://mods_smoke` 写正常/非白名单/缺脚本/非法清单四类包，
   断言 `Content.Mods` 只含 2 个合法包、非法包进 `ModLog`；表现层只加载 1 个
   `gdscript`，跳过 1 个、失败 1 个，脚本 `_ready` 读到 `mod_config_json`；
   Mods 面板可开合并显示四种状态。
9. **覆盖写** `tools/test-output.txt`，并以退出码表示结果。

最近一次本机输出：

```text
== smoke test ==
tick=2110
startHour=9 startDaytime=True
map=28x30 mapOk=True
plots=64
plotNodes=64
terrainNodes=1 terrainTiles=1680 expected=1680 terrainOk=True
cropSprites=10
buildings=8 wide(>=4 cells)=6
animals=5 idleAnimated=5
workers=3
visitors=2
animations: buildings=3 shadowActors=10 animationsOk=True
maturePlots=9
nightTint=True color=0.55/0.62/0.85
barnSlots=7
noticesAdded=3 queue=14
warehousePanel=True seedPanel=True actionPanel=True
warehouseSell: crop=tomato sold=6 gold=240 expected=240 sellOk=True
buildingPick=True workshop=338 wideCell=331 panel=True factoryProgress=0.25 factoryOk=True noticeOk=True buttonOk=True
animalPick=True chicken=339 panel=True feed=True feedButtonOk=True hungry=3->0 cycles=0->1
plotSwitch=True
saveRoundTrip=True fileRoundTrip=True badSaveRejected=True rebindOk=True
saveDetail: tick=2110/2110 gold=774/774 stock=55/55 crops=10/10 animals=5/5 workers=3/3 visitors=1/1 jobs=1/1 catchUp=0 rebind=True actors=18/18 plots=64/64
...（第 9–22 批断言省略，见 tools/test-output.txt）...
build: id=barn cell=20,19 cost=100 gold=999121->999021 buildings=8->9 world=8->9 placeOk=True
buildMode: rows=8/8 highlights=1 panelOk=True modeOk=True cancelOk=True
demolish: buildings=8 world=8 gold=999021 removal=0 ok=True
road: cell=1,1 cost=10 removeCost=0 count=258->259->258 gold=999021->999011->999011 placeOk=True removeOk=True
buildInvalid: noBuilding=NoBuildingAtCell noRoad=NotARoad ok=True allOk=True
result=PASS
```

### 4.1 字体与竖屏布局自检（headless）

```bash
python3 -I tools/godot.py --headless --path game -- --fontcheck
```

`--fontcheck` 会：

1. 加载 `assets/ui/FunfunTheme.tres` 的默认字体
   （`assets/fonts/FusionPixel-12px-zh_hans.woff2`）。
2. 对 HUD/提示实际用到的中文逐字调用 `Font.HasChar`，缺字直接列出并以非 0 退出。
3. 断言默认字号 ≥ 28、顶/底栏在屏幕内、相机按地图尺寸铺满可视区。
4. 打开仓库面板等一帧，断言 Header + 两行格子落在固定高度内、卖货按钮不出底栏。
5. 打开建造面板等一帧，断言第 5 个 tab、滚动区与行按钮/操作按钮都在 PanelBody 内，
   并走一遍「点建筑 → 可放格高亮 > 0 → 退出」。
6. 成功打印 `fontcheck ... result=PASS`；CI 的 `screenshots` job 会先跑这一步。

### 4.2 像素级 UI 自检（headless）

```bash
python3 -I tools/godot.py --headless --path game -- --uiaudit
```

`--uiaudit` 会遍历默认 HUD 与 **22 个面板/浮层状态**（仓库、种子、道具、建造、系统、天气、
商店、委托、技能、图鉴、日志、工人、采集、车辆、成长、城镇、观光、评鉴、剧情、Mod、
续档提示、新手引导），检查：

1. 所有 Control 的 `scale` 为整数；可见节点 `position/size/global_position` 为整数。
2. 所有 CanvasItem 的纹理 filter 解析为 Nearest（显式设置或项目默认）。
3. 主题 `StyleBox` 的 content/texture margin、border、corner radius 为整数；
   `StyleBoxFlat.ShadowSize` 必须为 0（禁止模糊阴影），有圆角/描边时关闭抗锯齿。
4. 所有 `BaseButton` 的 `_HasPoint` 命中区 ≥88×88（覆盖 `TouchTarget` 扩展区）。
5. 一致性扩展：色板、描边色、图标尺寸分组、间距阶梯（0/8/16/24）、字号阶梯
   （20/24/28/32/48）、圆角 token、阴影方向、真实开合动效（天气浮层 760×860 不越界）。
6. 成功打印 `uiaudit ... result=PASS`；任一失败以非 0 退出。

本机实测（Debug 构建）：

```text
[main] controls=1470 buttons=273 textures=48 styleboxes=34 shadows=310 strokes=40 fail=0 ok=True
overlay_motion: weather_rect=160,530 760x860 size_ok=True fits=True ok=True
...
[onboarding] controls=1500 buttons=285 textures=51 styleboxes=34 shadows=322 strokes=40 fail=0 ok=True
touch_targets: checked=285 below88=235 fail=0 ok=True
theme_consistency: types=85 styleboxes=32 checked=814
theme: default_texture_filter=0 fail=0 ok=True
consistency: icons=874 icon_sizes=[32x32,48x48] texts=15506 font_sizes=[20,24,28,32] spacings=6358 spacing_values=[0,8,16] styleboxes=814 radii=[16/16/16/16,6/6/6/6,8/8/8/8] icon_groups=[bible.rows=32,bottom.tabs=48,seed.grid=48,topbar=48,warehouse.grid=48,worker.rows=48]
violations: palette=0 stroke=0 icon=0 spacing=0 font_size=0 corner=0 shadow=0 layout=0 touch=0 total=0
result=PASS
```

> 235 个按钮原生尺寸小于 88，但通过 `TouchTarget` 扩展命中区后 `_HasPoint` 全部 ≥88，
> 所以 `touch_targets` 是 `below88=235 fail=0`。

配套的 `tools/check_pixel_imports.py` 检查 `game/assets/ui/**` 的 `.import`：
`mipmaps/generate=false`、`compress/mode=0`，以及项目默认纹理 filter=0。

### 4.3 压测与对象池（headless）

```bash
# 30×30 地图、64 作物、20 建筑、20 动物、10 工人；逐 tick 跑 600 次
python3 -I tools/godot.py --headless --path game -- --smoke --stress
```

`--stress` 让 `SimulationBootstrap` 注入 dev 压测内容（普通启动加 `--stress` 会直接进
压测世界并打开调试 HUD）。`--smoke --stress` 会：

1. 断言地图 30×30、地块/作物 64、建筑 20、动物 20、工人 10。
2. 预热 60 tick 后记录世界视图节点数（地形 + 地块 + 作物精灵 + actor + 装饰）。
3. 再逐 tick 推进 540 次（`StepTicks(1)`），每 tick 都走一遍 `WorldRoot.OnTicked`。
4. 断言视图节点数在起点/中点/终点一致、actor/地块/作物精灵节点不增长。
5. 断言单次刷新的世界查询峰值 ≤ 64，并打印均值；覆盖写 `tools/stress-output.txt`。

本机实测输出：

```text
stress: map=30x30 plots=64 crops=64 buildings=20 animals=20 workers=10 contentOk=True
stressNodes: start=181 mid=181 end=181 actors=52->52 plotNodes=64 cropNodes=64 planMarkNodes=128->128 planMarkVisible=0 stable=True
stressPools: buildings=20 animals=20 workers=10 activeCrops=64 plotNodes=64 ok=True
stressQueries: cap=64 firstPeak=34 secondPeak=34 firstAvg=4.2 secondAvg=4.1 samples=270/270 ok=True
stressTick: tick=735 ok=True
result=PASS
```

### 4.4 性能长跑（headless）

```bash
# 压测规模内容连续推进 50000 tick（预热 2000 tick，采样 10 次）；约 30–60 秒
python3 -I tools/godot.py --headless --path game -- --smoke --soak

# 缩短排障；--soak-heap-debug 打印每轮命令/每 400 tick 的 GC 后堆增量
python3 -I tools/godot.py --headless --path game -- --smoke --soak --soak-ticks=3000 --soak-heap-debug
```

`--smoke --soak` 复用 `--stress` 的 30×30 压测内容，固定步推进并每 400 tick 跑一轮
真实命令 churn（收获/补种/浇水/卖货/喂食/采集/工厂，以及解雇再雇、建造拆除），
断言：

1. 树节点 / 视图 / HUD / Timer / Tween 与基线一致；8 个视图层对象池（在用/空闲/上限）
   稳定且池总数与节点数对账。
2. GC 后托管堆：样本内波动 ≤ 3 MiB、净增长 ≤ 2 MiB、斜率受限。
3. 单帧世界查询峰值 ≤ 64；末段每 tick 耗时不超过首段 ×1.5+1 ms。
4. 动态 `Ticked` 探针每轮连接/断开后连接数回到基线、断开后不再触发；
   HUD 待播通知队列 ≤ 24。
5. 结果写 `tools/soak-output.txt`，本机实测输出：

```text
soak: requestedTicks=50000 warmup=2000 sampleTicks=5000 samples=10 ...
soakTicks: start=2135 end=52135 delta=50000 expected=50000 ok=True
soakNodes: ... hud=1295 ... stable=True
soakPools: ... stable=True actorPoolSum=53/53 plotPool=64/64 cropPool=64/64
soakHeap: baseline=2280872 end=2348584 ... growth=68832 slopePerSample=6376 slopeLimit=233016 ok=True
soakFrame: beforeMs=0.686 afterMs=0.604 deltaPct=-11.9 ok=True
soakQueries: cap=64 maxPeak=36 ok=True
soakSignals: baseline=188 withProbes=188 end=188 cycles=130 probeHits=2203 leaks=0 silent=True ok=True
soakTimers: timerNodes=1/1 tweens=0/0 noticeQueue=20/24 bounded=True ok=True
result=PASS
```

`--soak-hud-mask=` / `--soak-process-mask=` 是按位跳过 HUD 刷新 / `_Process` 子项的
排障开关，默认 0（全量执行）。

### 4.5 空态检查（`--emptycheck`）

```bash
python3 -I tools/godot.py --headless --path game -- --emptycheck
```

Debug 空列表内容（`--empty-content`：列表内容表置空、无初始库存/工人，保留作物/地图/日历）
启动后，逐个打开仓库/商店/委托/技能/图鉴/日志/工人/采集/车库/成长/城镇/观光/评鉴/道具/建造/剧情/Mod，
断言可见 `EmptyState` 均具备 48×48 图标、非空说明、≥88 的下一步按钮且可点击；同时断言
地块信息面板在无工人/无作物时给出对应引导。全部通过输出 `emptycheck ... result=PASS`。

### 4.6 截图模式（需显示环境，CI 用）

统一入口（Debug 构建；`--demo=` 只驱动表现层，不重算规则）：

```bash
python3 -I tools/godot.py --path game -- "--shot=$PWD/artifacts/<name>.png" [--view=<W>x<H>] [--demo=<demo>] [--stress] [--empty-content]
```

`--view=` 强制窗口物理尺寸（默认 CI 截图口径 1080x1920）；三档截图为
`1080x1920`（基准 80 张）、`1170x2532`（19.5:9 共 2 张）、`1536x2048`（4:3 共 2 张），
合计 **84 张**，CI 会对每张 PNG 断言实际宽高。下表按 CI `capture` 顺序排列（与
`Main.Demo.cs` 的 79 个 `case` + `main` + 4 张多分辨率一一对应）：

| 截图名 | `--demo` | 画面证据 |
|---|---|---|
| `main` | —（默认启动） | 首屏农场、顶栏/底栏、相机铺满 |
| `selected` | `select` | 选中地块、黄色高亮与信息条 |
| `mature` | `mature` | 600 tick 后成熟作物、选中框与信息条 |
| `warehouse` | `warehouse` | 仓库估值/单价/卖货按钮 |
| `main-1170x2532` | —（`--view=1170x2532`） | 19.5:9 首屏 |
| `warehouse-1170x2532` | `warehouse`（`--view=1170x2532`） | 19.5:9 仓库面板 |
| `main-1536x2048` | —（`--view=1536x2048`） | 4:3 首屏 |
| `warehouse-1536x2048` | `warehouse`（`--view=1536x2048`） | 4:3 仓库面板 |
| `quantity` | `quantity` | 1/10/全部、滑条与「卖出」 |
| `empty-warehouse` | `empty-warehouse` + `--empty-content` | 仓库空态：图标+说明+「去选种子」 |
| `empty-shop` | `empty-shop` + `--empty-content` | 商店空态：图标+说明+「去种地」 |
| `empty-workers` | `empty-workers` + `--empty-content` | 工人面板空态：图标+说明+下一步 |
| `empty-log` | `empty-log` + `--empty-content` | 事件日志空态：图标+说明+「去种地」 |
| `toast-fail` | `toast-fail` | 失败 toast：红色底 + 告警图标，位于顶栏下方 |
| `weather` | `weather` | 本周/下周/当季作物浮层 |
| `spring` | `spring` | 春绿地形、水岸高光与静态波纹（相机聚焦水池） |
| `autumn` | `autumn` | 秋黄地形、6 个丰收季干草垛/木桶、秋日期 |
| `winter` | `winter` | 冬季 09:00 默认全景：冬淡色调 + 飘雪粒子 |
| `rain` | `rain` | 19:00 雨天雨丝 + 轻微湿润色 + 地面溅水涟漪 + 水岸高光 |
| `night` | `night` | 次日 04:00 夜间偏蓝色调、晴天无雨湿残留 |
| `sold` | `sold` | 卖光提示、库存归零与金币变化 |
| `seeds` | `seeds` | 种子选择面板 |
| `crop-detail` | `crop-detail` | 作物详情浮层：胡萝卜 12 行只读字段 |
| `items` | `items` | 6 条道具、持有数与单价 |
| `item-detail` | `item-detail` | 道具详情浮层：肥料 6 行只读字段 |
| `item-used` | `item-used` | 全田使用道具与飘字 |
| `item-plot` | `item-plot` | 单地块使用与目标 #N |
| `build` | `build` | 8 栋建筑、造价与铺路/拆除入口 |
| `build-place` | `build-place` | 地图绿色可放格高亮 |
| `build-detail` | `build-detail` | 建筑详情浮层：住宅 15 行只读字段 |
| `land` | `land` | 土地区待售/已购/清障 |
| `craft` | `craft` | 加工与组合配方、开工状态 |
| `recipe-detail` | `recipe-detail` | 配方详情浮层：炖菜预制 8 行只读字段 |
| `animal-detail` | `animal-detail` | 动物详情浮层：奶牛 7 行只读字段 |
| `gather` | `gather` | 可采/冷却/季节关闭与采集飘字 |
| `gather-detail` | `gather-detail` | 采集点详情浮层：红叶林 8 行只读字段 |
| `vehicle` | `vehicle` | 手推车购买与 2 级载重 |
| `vehicle-detail` | `vehicle-detail` | 车辆详情浮层：手推车 12 行只读字段 |
| `worker-detail` | `worker-detail` | 工人详情浮层：农夫模板 16 行只读字段 |
| `workers` | `workers` | 雇佣/装备/在岗工人与相机定位 |
| `plot-plan` | `plot-plan` | 复耕/撂荒/种植计划/指定工人 |
| `license` | `license` | 草莓执照购买后解锁 |
| `research` | `research` | 研究树前置禁用与可研究行 |
| `growth-detail` | `growth-detail` | 成长详情浮层：「胡萝卜育种」6 行只读字段 |
| `place` | `place` | 场所开放条件/已开放 |
| `invest` | `invest` | 投资份额/分红/追加 |
| `town-detail` | `town-detail` | 城镇详情浮层：农夫市集 5 行 / 面包坊债券 7 行 |
| `tours` | `tours` | 发现/冷却/未发现与奖励飘字 |
| `tour-detail` | `tour-detail` | 观光详情浮层：星光露营 13 行只读字段 |
| `contest` | `contest` | 已评/开放/已报名与奖金 |
| `contest-detail` | `contest-detail` | 评鉴详情浮层：鲜蛋品鉴 12 行只读字段 |
| `story` | `story` | 剧情标题/正文/选项弹窗 |
| `order` | `order` | 顶栏顾客订单条与「交付」 |
| `building` | `building` | 多格建筑选中框、进度条与开工 |
| `animal` | `animal` | 鸡饥饿状态与「喂食」 |
| `shop` | `shop` | 动物商店价目与已养数 |
| `bought` | `bought` | 买动物后的计数/金币/飘字 |
| `requests` | `requests` | 两条可接委托 |
| `request-delivered` | `request-delivered` | 一键交付后的完成状态 |
| `request-detail` | `request-detail` | 委托详情浮层：农场早餐 11 行只读字段 |
| `request-partial` | `request-partial` | 只交 3/6 的部分进度 |
| `skills` | `skills` | 技能商店 3 槽位 |
| `skill-bought` | `skill-bought` | 买下后「已售」与扣费 |
| `skill-detail` | `skill-detail` | 技能详情浮层与逐条效果 |
| `bibles` | `bibles` | 图鉴 1/7 与「？？？」 |
| `bible-discovered` | `bible-discovered` | 第二次收获 2/7 与新图鉴飘字 |
| `bible-detail` | `bible-detail` | 已发现条目的详情浮层与作物数值 |
| `log` | `log` | 收获/卖货两条日志 |
| `log-filter` | `log-filter` | 5 个分类 tab 与市场筛选 |
| `log-unread` | `log-unread` | 顶栏「日志」未读红点 |
| `nightrain` | `nightrain` | 20:00 夜晚 + 雨天色调 + 地面溅水涟漪 |
| `pause` | `pause` | 全屏 30% 暗层、「已暂停」缎带与置灰的速度按钮 |
| `system` | `system` | 系统面板槽位时间与 tick |
| `settings-audio` | `settings-audio` | 主/音效/音乐三条音量滑条 |
| `slots` | `slots` | 三档存档保存/读取/删除 |
| `mods` | `mods` | 已加载/跳过/失败/隔离与 Mod 面板 |
| `help` | `help` | 帮助浮层：玩法说明四段标题与滚动区 |
| `onboarding` | `onboarding` | 新手引导第 1 步「点地块」高亮框、说明与下一步/跳过 |
| `quick-water` | `quick-water` | 顶栏收/喂/浇三徽标，并选中缺水未成熟地块 |
| `anim-crop` | `anim-crop` | 作物阶段弹跳与成熟淡金闪定格 |
| `anim-harvest` | `anim-harvest` | 收获粒子与「+N」数量飘字 |
| `anim-build` | `anim-build` | 建造落地烟尘与轻微震动定格 |
| `anim-animal` | `anim-animal` | 动物产出头顶图标气泡 |
| `stress` | `stress` + `--stress` | 30×30 压测世界与调试 HUD |

`tools/check_demo_coverage.py` 会断言上表与 `Main.Demo.cs` 的 `case` 一一对应；
CI 的 `screenshots` job 逐张产出并做 md5 两两去重，任何一张缺失或重复都会红。

`--shot=` 等 30 帧后保存 viewport PNG 并以退出码 0 结束；`--demo=` 只驱动表现层
（选中地块、打开面板、推进 tick 到夜晚/雨天），不重算规则。dev 新档是 09:00 白天，
正常运行时会有 1.2 秒相机推近开场；截图模式与 `--fontcheck` 不播开场，保证画面稳定。
截图模式必须用 Debug 构建（依赖 `game/dev` 假模拟器）。本机没有 Xvfb，
`--headless --shot` 走 dummy renderer 拿不到纹理，真实截图由 CI 的 `screenshots` job 产出。

### 4.7 全量覆盖与样式门禁（本地 / CI）

```bash
# 52 条契约命令是否都在 Main.Smoke* 里有执行或校验路径
python3 -I tools/check_command_coverage.py

# 每个 --demo 是否都有 CI 截图，截图清单与去重门禁是否同步
python3 -I tools/check_demo_coverage.py

# UI 纹理导入：关 mipmap、关压缩；项目默认 filter = Nearest
python3 -I tools/check_pixel_imports.py

# 正文/按钮/禁用态文字对比度 ≥ 4.5:1（主题与九宫格取样底色）
python3 -I tools/check_contrast.py

# 失败码中文文案：除 None 外零缺项，不出现「错误码」裸码文案
python3 -I tools/check_error_text.py
```

全部脚本都是纯标准库、只读源码；CI 的 `build` job 在 `--uiaudit` 之后执行。本机实测：

```text
command coverage: PASS commands=52/52
demo coverage: PASS demos=79 captures=84 gate=84
pixel_imports: checked=59 errors=0
contrast: PASS checks=69 min=3.12 min_body=4.52
error_text: PASS enum=71 translated=70 missing=0
```

`--smoke` 末尾的 `commands:` 行汇总 12 条命令断言（WaterPlot、
PlaceBuildingAtNextFree、PlaceRoadAny、RemoveRoadAny、FeedAnimals、UpgradeVehicle、
PurchaseLicense、GrantSkill、DiscoverTours、SetSpeed、ScheduleDelayedEvent、
AppendEventLog）。

### 4.8 最终验收回归实测（2026-12-19）

在基线 `e0ddd6f` 上按顺序重跑：

```bash
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Debug
python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Release -warnaserror
python3 -I tools/godot.py --headless --path game --import
python3 -I tools/godot.py --headless --path game -- --smoke
python3 -I tools/godot.py --headless --path game -- --smoke --stress
python3 -I tools/godot.py --headless --path game -- --fontcheck
python3 -I tools/godot.py --headless --path game -- --uiaudit
python3 -I tools/godot.py --headless --path game -- --emptycheck
python3 -I tools/godot.py --headless --path game -- --smoke --soak
python3 -I tools/check_command_coverage.py
python3 -I tools/check_demo_coverage.py
python3 -I tools/check_pixel_imports.py
python3 -I tools/check_contrast.py
python3 -I tools/check_error_text.py
```

实测结果：

```text
Debug build:     Build succeeded. 0 Warning(s) 0 Error(s)
Release build:   Build succeeded. 0 Warning(s) 0 Error(s)
--import:        完成（本机无 Android SDK 的探测提示不影响退出码）
--smoke:         result=PASS（tick=2110）
--smoke --stress: result=PASS（nodes 181 稳定，queries peak=34<=64）
--fontcheck:     result=PASS（1080x1920 / 1170x2532 / 1536x2048 三档）
--uiaudit:       result=PASS（checked=285 below88=235 fail=0；violations total=0）
--emptycheck:    result=PASS
--smoke --soak:  result=PASS（50000 tick，heap growth=68832）
契约 diff:       docs/ 与 src/Funfun.Sim.Abstractions/ 均为空
截图核验:        83/83 存在、尺寸匹配、md5 两两不同（交付/表现层截图）
```

本机没有 Xvfb / libGL，截图不在本机重渲染；`交付/表现层截图/` 84 张为 CI 9546d97
（run 50468263027）产出，md5 与 CI artifact 逐字节一致；推送后 CI `screenshots` job
会按同清单重出并执行同一 md5 门禁。
完整结论与已知限制见 `design/最终验收报告.md`。

## 5. Debug / Release 行为差异

- **Debug**：`SimulationBootstrap` 使用 `game/dev` 的 `DevSimulationFactory`，
  不需要正式模拟层即可运行与自测。
- **Release**：不引用 `game/dev`（csproj 条件引用 + `#if DEBUG` 分支）。
  正式 `Funfun.Sim` 实现尚未交付，Release 启动会打印：

  `正式模拟层 Funfun.Sim 尚未交付；Release 构建不注入 dev 假数据。`

  随后以退出码 2 结束。这是预期行为，不是构建故障。
- 正式模拟层交付后，只需替换 `SimulationBootstrap.TryCreate` 里的工厂创建，
  表现层其它代码不需要改。

## 6. Android 导出（CI 出 Debug 演示包）

`game/export_presets.cfg` 已配置：

- 包名 `com.nonvioce.funfun`
- minSdk / targetSdk 使用导出模板默认值；`use_gradle_build=false` 时
  Godot 不允许覆盖这两项（写了 `gradle_build/min_sdk` / `target_sdk`
  会直接拒绝导出）
- arm64-v8a
- 导出路径 `build/android/funfun-demo-debug.apk`
- 竖屏由 `project.godot` 的 `display/window/handheld/orientation=1` 保证
- `rendering/textures/vram_compression/import_etc2_astc=true`（Android 导出硬要求）
- `runnable=false`：只影响编辑器「运行」按钮，不影响
  `godot --export-debug "Android" ...`；这样在本机没有 SDK 时
  `--import` 不会触发 Android 运行校验。

### 6.1 为什么当前是 Debug 演示包

正式模拟层 `Funfun.Sim` 尚未交付。Release 包会在启动时打印
「正式模拟层 Funfun.Sim 尚未交付」并退出；Debug 包引用 `game/dev` 假模拟器，
安装后能真正打开看画面。因此 CI 的 `android` job 目前：

1. `dotnet build game/Funfun.Game.sln -c Debug` 与 `-c ExportDebug`（后者是 Godot
   导出插件实际 publish 的配置），并断言 `Funfun.Game.dll` / `Funfun.Game.DevSim.dll` /
   `Funfun.Sim.Abstractions.dll` 三份都在对应 bin 目录。
2. `godot --headless --path game --export-debug "Android" .../funfun-demo-debug.apk`
   （CI 在 runner 工作区注入 debug keystore，不改仓库里的 `export_presets.cfg`）。
3. 用 `unzip -l` 断言 APK 内含 `classes.dex`、`lib/arm64-v8a/libgodot_android.so`、
   publish 目录下三份 DLL 与中文字体（`.fontdata` 或 `assets/fonts/`）；
   用 `aapt2 dump badging` 断言包名 `com.nonvioce.funfun` / `versionCode=1`，
   用 `aapt2 dump xmltree` 断言 `screenOrientation=0x1`（竖屏），缺任一项 job 直接红。
4. 上传 artifact `funfun-demo-apk`。

**演示包数据来自假模拟器，不代表正式玩法数值。**

### 6.2 Release 导出

Release 导出步骤已作为注释保留在 `.github/workflows/ci.yml` 的 `android` job 末尾。
等模拟层交付、`SimulationBootstrap` 换成正式工厂后再启用，产物命名
`funfun-release.apk`。不要为了 CI 变绿提前打开。

本机没有 Android SDK / 导出模板，无法本地产出 APK；APK 留给 CI 构建。

> 环境提示：如果本机全局 Godot EditorSettings 里的
> `export/android/android_sdk_path` 指向不存在的 SDK，`--import` 会打印一行
> `Unable to open Android 'build-tools' directory.`。这是 Android 导出插件对
> 本机环境的探测，不是资源导入错误，命令退出码仍为 0。
