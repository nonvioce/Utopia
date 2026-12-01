# Utopia · M5 垂直切片

模拟经营 + 战斗(类环世界)单机游戏。SimCore 为纯 C# 确定性 30Hz 模拟层;**表现层为 GDScript**(`src/Game/*.gd`),C# 仅保留 `src/Bridge/SimHost.cs`(SimCore 宿主 + SDF 工作线程访问)与 `src/GameCore`(纯 C# SDF 数学)。

## 快速开始

```bash
cd Utopia                            # 仓库根的 Utopia/ 目录
dotnet build Utopia.csproj           # 仅编译 C# SimHost 桥
# GDScript 表现层首次运行/新增 .gd 后:
"...console.exe" --headless --path . --import
dotnet test tests/SimCore.Tests/SimCore.Tests.csproj
dotnet test tests/Game.Tests/Game.Tests.csproj
```

用 **Godot 4.7.2 mono** 运行(非 mono 版不能加载 C#；Linux 用 `godot-mono`):

```
C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe --path .
```

首次/素材变更后重新导入:

```bash
python -I tools/gen_gather_content.py   # 采集内容数据 + 中文名
python -I tools/build_assets.py         # 图集 + 元数据(校验一一对应)
"...console.exe" --headless --path . --import
```

## 操作

| 输入 | 行为 |
|---|---|
| WASD / 方向键 / 左摇杆 | 移动（轻点 1 格；按住连续；松开即停） |
| Shift | 翻滚 |
| 1–9 / 十字键左右 | 选择快捷栏物品(选中高亮,名称显示在栏上方) |
| 左键 | 单击立即攻击一次，长按连续攻击；用选中工具采集/拆除玩家方块；左键收获成熟作物 |
| 右键 | 使用选中物品(食物/药/书)；放置选中方块；播种选中种子；浇水壶/肥料/农药作用于地块；NPC 对话/交易、捕兽网抓捕 |
| Q E R F / LB+右摇杆 | 技能槽 0–3 / 环形技能菜单 |
| Tab / C / G / J / K | 背包与装备 / 合成 / 商铺 / 任务 / 自动化面板 |
| M / N | 机器模式(需选中机器套件) / 切换机器类型 |
| 背包内 Shift+左键 | 把物品放入当前快捷栏格 |
| Ctrl+S / Ctrl+L | 手动存档 / 读手动档(编辑器内运行推荐) |
| F5 / F9 / F8 / F10 | 手动存档 / 读手动 / 读自动 / 重开 |
| Esc | 取消模式/目标 |
| 死亡后 Enter | 重生 |
| 手柄 | A 交互 · X/RT 攻击 · Y 背包 · RB 合成 · Back 商铺 · Start 任务 · LB 技能环 · LT 农活 · B 取消 |

## 采集内容（M1.5）

- **76 种采集物**：树木 15、野生作物 21、矿石/岩石 13、浆果/灌木 4、倒木/树桩 3、花草/草药 9、蘑菇 8、蜂巢/鸟巢 2、泉水 1。
- 草/石双基底散布：植物在草地，矿脉/巨岩在山地；悬停显示名称与所需工具（T0 徒手 / T1 石镐 / T2 铁镐）。
- 基础包之外还用了 Cute Fantasy 的 ShroomLands/Volcano 珍稀素材（巨型蘑菇、菌晶、黑曜石、火焰花/霜焰花）。
- 采集链：燧石堆（徒手）→ 石块 → 石镐 → 铜/铁 → 铁镐 → 金/宝石；新增铜锭/金锭/铁镐/宝石护符配方。
- 内容与图集由脚本生成（见 `assets/README.md`）；句柄稳定，旧存档无需迁移。

## M3 自动化内容（2026-10-26）

- **8 种机器**：熔炉、装配机、燃煤发电机、管道、灌溉机、哥布林刷怪塔、逻辑开关、逻辑灯；机械套件配方。
- **能源/管道/逻辑网络**：自动连接相邻同类节点；缺能机器停工；管道组件自动转运物品；开关点灯。
- **加权 A* 寻路**：玩家/宠物/NPC 在已加载区域绕开石墙，跨未加载区回退直线。
- **AICore 劳动/小队**：宠物任务队列（采集/农活/战斗/守卫）、跟随/停留/攻击/移动指令，随存档保存。
- **性能门禁**：10000 机器平均 tick <8ms；20 被动 × 200 角色单实体派发 <0.1ms（PerfSerial）。

## M2 种田内容（2026-10-26）

- **28 种作物**：种子→作物映射；多阶段生长、温湿度/气候/虫害/基因表现；收获留种。
- **基因选种**：4 位点孟德尔基因（生长/产量/抗虫/耐候）；两块成熟同作物杂交写入品种库，之后播种继承改良。
- **卵生孵化**：哥布林产蛋 → 蛋实体 → 到期孵化；蛋与繁殖冷却入档。
- **城镇经济**：商人/农民/守卫 NPC（代码层）；城镇库存与买卖价差、每日 NPC 供需、动态物价；道德警惕价格翻倍、敌视/通缉封锁。> 注：开局城镇 NPC 生成暂时关闭（出生点 4 个静态 NPC 被要求移除），商店 G/任务板仍可用；`SpawnTownNpcs` 保留给测试与数据驱动城镇。
- **道德后果**：偷摘作物/杀 NPC 扣分；通缉后守卫追击、商店拒交易、任务停发。
- **动态任务板**：每游戏日刷新委托（目标/数量/奖励随机），可重复接取。
- **被动/融合铺量**：6 条被动 + 9 条六方向融合知识，仅数据表生效。
- **手柄完整适配**：移动/交互/攻击/背包/合成/商铺/任务/技能环/农活 + UI 焦点导航 + 瞄准辅助 + 提示切换。

## M4 内容（2026-10-30）

- **每粒种子基因**：种子栈带基因组，播种继承、收获携带、存档往返；不同基因不合并。
- **耕地/水具/肥料/农药**：耕地方块（保湿 + 增产）、浇水壶（手动浇水门槛）、肥料（肥力 0.5–1.5）、农药（清除虫害）；在快捷栏选中对应物品后右键地块使用。
- **跨种族基因映射**：基因表 `cross_compat.locus_map`，人/哥布林互配。
- **孵化器**：`machine:incubator` 自动孵化半径内到期蛋。
- **任务优先级/失败回滚**：0x190 按优先级排序；无目标/无地块任务自动回滚并广播。
- **小队任意目标格**：C1 `SquadOrderCell`。
- **主线与 Boss**：巨魔王（Boss 被动 + 王冠掉落）；主线 4 环（教学→小镇→农事→巨魔王）；商人/农民/守卫对话树。
- **天气表现**：雨/雪/风暴全屏粒子 + 程序化环境声。
- **NPC 作息/小队**：可选 schedules 表；NPC 队长下发小队/农活任务（数据待填）。
- **物品部件**：parts 表 + items.parts 引用（定义级属性合并；数据待填）。
- **SQLite 存档**：SimHost 使用 SQLite 主 + 旧 JSON 读兜底；每槽 meta.db + region.rcg。
- **平衡推演**：`dotnet run --project tools/BalanceSim -- --data data --trials 20`；`--probe` 采样水域/石地/群系占比。
- **水域/世界生成**：海/河/湖（不可通行）+ 沙滩过渡；石地按群系低频成片集中；`data/worldgen/default.json` + `biomes.weight/terrain_weights` 数据驱动；水域附近湿度升高、作物免浇水；灌溉机需靠近水域取水。
- **雨天表现**：路面积水反光/雨滴环 + 水面雨滴环；`--water-demo` 自动定位水域截图。
- **SDF 优化**：同质区块不再提交 SDF 任务，只有草石混合区块计算距离场。

## M5 垂直切片（2026-11-02）

- **数据驱动村庄**：`data/towns/village.json` 在 (0,42) 放置木屋/篝火/农田与商人/农民×2/守卫；旧档读入补生成。
- **巨魔王巢穴**：新档扫描最近 `biome:ruins` 生成 Boss 与石墙巢穴；Lv5 打不过、Lv8 起可稳定击杀。
- **60 条成就**：主 5 / 生活 40 / 探索 15；支持击杀/收集/对话/建造/到达/采集；J 面板两列显示，解锁 toast + 音效。
- **任务**：动态模板 12 个（每日 3 条、类型不重复）+ 手写支线 8 条（商/农/守卫接取），共 24 个任务。
- **等级成长**：`classes.stat_growth.per_level` 接线；升级提升生命/攻击等属性。
- **开局武器与快捷栏**：木剑自动装备；快捷栏 9 格（1–9/滚轮），物品名称/耐久像背包一样在鼠标悬停时显示。
- **试玩平衡**：10 个可选种族基础属性整体上调；种族/职业正面被动增强，诅咒类负面被动保持不变。
- **平衡命令**：
  ```bash
  dotnet run --project tools/BalanceSim -- --data data --trials 20
  dotnet run --project tools/BalanceSim -- --data data --trials 20 --boss --level 8 \
	  --weapon item:iron_sword --armor item:iron_armor
  ```

## 昼夜光照（2026-10-29）

- `src/Game/world/Lighting.gd`：`CanvasModulate` 环境色（黎明冷蓝 / 白天中性 / 黄昏暖橙 / 夜晚近黑）+ `PointLight2D` 篝火与逻辑灯的径向暖光，带 falloff、双频闪烁；夜间玩家有微弱个人光，避免全黑不可操作。
- 仿 Don't Starve：光源外接近全黑；HUD 在独立 CanvasLayer，不受环境色影响；黄昏/夜晚切换有 toast 提示。
- 地形图集修正：木地板改用 `Grass_Tiles_1 (9,7)` 内部块；`(8,7)` 是带暗边的边缘块，会让地板出现规则竖缝。

## 自检

```bash
"...console.exe" --path . -- --rc-demo       # 辐射级联 GPU 链路/光图(需 Forward+)
"...console.exe" --path . -- --m3-demo       # 机器流水线/逻辑/灌溉/刷怪塔/宠物劳动
"...console.exe" --path . -- --drop-demo     # 地面掉落/拾取
"...console.exe" --path . -- --weapon-demo   # 武器技能轨
"...console.exe" --path . -- --spawn-demo    # 群系自然刷怪
"...console.exe" --path . -- --dialogue-demo # 对话面板
"...console.exe" --path . -- --water-demo    # 水域/近水/雨天场景截图
"...console.exe" --path . -- --light-demo    # 3×3 木地板 + 篝火 + 快进到夜晚(光照)
"...console.exe" --path . -- --m2-demo       # 播种/生长/杂交/收获/交易/任务/NPC
"...console.exe" --path . -- --pad-demo      # 手柄面板/技能环/交互路径
"...console.exe" --path . -- --m1-demo       # 读书/锻造/装备/篝火/建造/抓捕/存读档
"...console.exe" --path . -- --load-demo     # 直接读槽 1 并打印 ok/tick/位置
"...console.exe" --path . -- --ui-demo       # 背包/合成面板 + 点击合成自检
"...console.exe" --path . -- --demo          # 采集/战斗/建造/存读档
"...console.exe" --path . -- --input-demo    # 输入路由
"...console.exe" --path . -- --death-demo    # 死亡/重生
```

## CI

```bash
bash tools/ci.sh          # Linux / Git Bash
# Windows PowerShell: powershell -ExecutionPolicy Bypass -File tools\ci.ps1
```

content-validate → 尺寸门禁 → build+analyzer → 警告棘轮(4b) → 重复率棘轮(4c) → 测试+覆盖率门禁(总 ≥70%/Mech ≥90%)→ 性能 → Game 测试 → Godot headless 冒烟 → 截图冒烟(主菜单/村庄/巢穴/RC 光图,每条 120 秒墙钟超时)。

截图冒烟必须开真窗口(`--headless` 不渲染:headless 下连截图文件都不会生成 —— `_save_screenshot` 返回 `ERR_UNAVAILABLE`,是「没有文件」而不是「一张黑图」),判据只有存在/非 0 字节/尺寸 ≥100×100/非纯黑非纯白,不做像素比对。`--quit-after` 数的是帧不是墙钟,所以每条截图另加 120 秒墙钟超时(超时判红并提示 `UTOPIA_SKIP_SHOTS=1`)。无显示设备时只能用 `UTOPIA_SKIP_SHOTS=1` 显式跳过,脚本会打印警告;**不会静默跳过**。截图写到系统临时目录(`utopia_shots_<PID>`,并发运行互不干扰),不进仓库。headless 同样拿不到画面,可用 `cd Utopia && godot --headless --path . --script res://tools/probe_headless_frame.gd` 自证(`verdict != frame_ok`、退出码 2),详见 `文档/技术设计/N-010-无头画面验证报告.md`。

## 文档

- `文档/游戏架构.md` — **总架构**（设计/ADR + as-built 架构图/通道/Tick/事件命令 + 表现层/资源包）
- `文档/已完成功能清单.md` — 按里程碑的完成功能、内容规模与测试现状
- `文档/数据驱动配置手册.md` — 22 张内容表的实际字段、DSL、句柄与排错
- `文档/实现文档.md` — **M4/M5/打磨 as-built**（缺口/群系/掉落/技能/基因/耕地/派系/多城镇/SQLite + 垂直切片 + 水域/世界生成/天气/SDF）
- **M0–M3 历史 as-built**：`文档/归档/里程碑历史/`（仅追溯用；当前状态见 `已完成功能清单.md`）
- 表现层语言：**GDScript**（`src/Game/<layer>/*.gd`）；`src/Bridge/SimHost.cs` 为 C# 宿主桥；旧 C# 表现层归档在 `legacy/GameCSharp/`
- `文档/技术设计/` — 00-06/08/09/10/12 设计文档（07、11 已归档）
- `assets/README.md` — 素材来源与授权(不可再分发素材本身)
