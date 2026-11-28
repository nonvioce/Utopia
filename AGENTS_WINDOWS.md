# AGENTS_WINDOWS.md

面向在本仓库工作的编码代理（OpenCode / Claude Code）。**Windows 设备专用**。平台无关的规则与 `AGENTS_LINUX.md` 保持一致，改规则时两份一起改。

## 用户工作流（必须遵守）

- **Windows 不需要 rsync**：两台设备之间由第三方同步软件自动同步整个仓库（忽略规则见仓库根 `.stignore`）。**不要**执行 `rsync`、`robocopy /MIR`、`git clean -xdf`、`~/rsync2nas` 之类的镜像/批量删除命令——会与同步软件叠加，在另一台设备上造成大范围删除。
- 开工前先确认同步已落地：刚在另一台设备保存的文件应当已经出现，时间戳/内容正确。半同步状态下不要编译、不要 commit。
- 同一批文件一次只在一台设备上改；改完保存，等同步完成再切设备。出现冲突副本（文件名带 conflict / 冲突 字样）时手工合并，**不要**让同步软件“保留较新”自动胜出。
- `.git/` 与 `.godot/` 也在同步范围内（`.stignore` 未排除）：两台设备不要同时执行 git 操作，也不要同时开着同一个 Godot 编辑器。
- 游戏架构主要参考 `文档/游戏架构.md`；Godot 项目在 `Utopia/`。
- 不确定怎么实现此功能？请参考文件夹：`向前辈学习/`，查看别的游戏怎么实现此功能。

## 代码质量硬规则（详见 `文档/代码质量守则.md`）

- **每批改动结束必须 commit**，里程碑打 tag；不提交 `bin/ obj/ .godot/ artifacts/` 与存档。
- **尺寸门禁**：`python -I tools/check_size.py`（CI 第 2 步）。新文件 `.cs` ≤800 / `.gd` ≤500、单函数 ≤80；存量超标记在 `tools/size_baseline.json`，**只许变小**。想在超标文件里加功能，先搬出去。
- **新代码不得复制已有逻辑**；出现第二份 = 当场抽公共实现。
- 新增系统/入口/面板前先过 `文档/设计原则-简单规则与涌现.md` 的检查单（阶段配额、三问、内容豁免入口不豁免）。
- 新分支/循环/解析必须有测试；bug 修复必须带回归测试。
- **提交前必须对齐文档（硬性，Claude 本人在 commit 前做，逐项自查）**：文档不是「以后补」，是**同一次 commit 的一部分**。按清单逐项打勾，commit message 末尾附一行「文档对齐：<改了哪些文档>」，缺这行一律打回：
  1. **`文档/实现文档.md`（每批必写）**——as-built 记录：本批目标、落地的文件/类/数据表/事件/存档字段、确定性影响（RngStream/更新顺序/跨边界调度刻）、验收实测值、遗留项。按里程碑顺序续写，不另起文档。
  2. **`文档/游戏架构.md`（有架构改动必须改）**——新增/变更的域、通道与事件、更新顺序、依赖方向与分层、存档结构、线程或线程模型变化。**只加功能不难看，改契约必须写**——更新顺序与事件语义是存档兼容的 ABI。
  3. **`文档/已完成功能清单.md`（玩家能看到就要写）**——一行一个功能：能做什么、怎么操作（键位/入口）、有何限制。
  4. **`文档/素材清单.md`（有新增素材就要写）**——新增贴图/图集/动画/音效/字体/BGM：文件名、尺寸或时长、用途、来源（自绘/生成/占位）。占位素材也要写，否则以后没人知道哪个是暂用的。
  5. **`文档/数据驱动配置手册.md`（有表/字段就写）**——新表、新字段、取值范围、默认值、引用约束。
  6. **`Utopia/tools/size_baseline.json` / `Determinism/README.md`（基线漂移时）**。
  判定标准：**代码改了文档没写 = 未对齐，打回；文档写了代码没实现 = 假对齐，打回**。评审与 PM 验收都会查这一项。
- **其它文档同批更新**：新表/新字段 → `数据驱动配置手册.md`；新域/事件 → `游戏架构.md`；玩家可见功能 → `已完成功能清单.md`；基线漂移 → `Determinism/README.md`。
- **Basic Memory 自动沉淀**：开工先 `bm-orient`/搜索相关 `decisions/`、`sessions/`；可复用决策用 `bm-decide`；每批/交接/关机前用 `bm-checkpoint`；写记忆前按 `bm-writing`。项目 `utopia`，目录约定与边界见 `CLAUDE.md`。
- **每批收尾必须落一篇会话笔记（硬性，与提交前文档对齐同级）**：每批合并进 master 后，用 `bm-checkpoint` 在 `Vault/Claude经验/sessions/` 新建一篇（内容：本批目标、踩过的坑＋证据 commit/文件/日志、做过的决策与放弃的方案、下次遇到同类问题的识别点）。**没有新笔记 = 收尾未完成，PM 验收直接打回**；判定看 `Vault/Claude经验/sessions/` 里最新文件的日期是否 ≥ 本批合并日，不看口述。周末 20:00 的周反思依赖这批笔记产出，断更即整套经验沉淀停摆。
- 改完跑 `powershell -ExecutionPolicy Bypass -File tools\ci.ps1`（Git Bash 下 `bash tools/ci.sh`）并保持全绿；验收命令写进 commit message。

## 仓库布局

- `Utopia/` — Godot 4.7.2 .NET 项目（SimCore / GameCore / SimHost 桥 / GDScript 表现层 / data / tests / tools）
- `文档/` — 架构、`技术设计/00-06/08/09/10/12`（07、11 已归档）、各里程碑 as-built
- `素材/` — 未入库的原始素材包（.gitignore）
- `向前辈学习/` — 第三方参考源码（.gitignore）

改代码前先读当前权威文档（M0–M3 as-built 已归档到 `文档/归档/里程碑历史/`，仅追溯用；当前权威清单见 `文档/归档/README.md`）：`游戏架构.md`、`实现文档.md`、`已完成功能清单.md`、`数据驱动配置手册.md`。与代码冲突时以代码 + 最新 as-built 为准。

## 环境（Windows）

- **仓库根目录 = 本文件所在目录**（本机为 `C:\Users\Administrator\Desktop\游戏制作漫漫长路`）。旧笔记里的 `Y:\` 映射盘在本机不存在；文档和命令不要写死盘符。
- **Git**：`C:\Program Files\Git`（`bin\git.exe`、`bin\bash.exe`），本机 Git 2.53。`git` 不一定在代理 shell 的 PATH 里，用全路径 `C:\PROGRA~1\Git\bin\git.exe` 或 Git Bash 执行。
  - `core.ignorecase=true`（Windows 创建）、`core.autocrlf=true`（检出为 CRLF）。仓库**没有** `.gitattributes`：跨设备改同一文件时不要把整文件换行差异混进 diff；要统一换行需单独批次全库处理。
- **Godot 必须是 4.7.2 mono/.NET**（非 mono 版无法加载 C#）：
  `C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
  要 stdout 就用 `_console.exe`；无窗口运行同理。
- **Godot MCP**：用 `godot-editor-mcp`（版本须与本仓库 `Utopia/addons/godot_mcp/plugin.cfg` 一致，当前 2026.10.15），**不要**用 `@coding-solo/godot-mcp`。桥接 `ws://127.0.0.1:9081`（9080 被系统保护进程 `DownloadSDKServer.exe` 占用），编辑器插件主动外连；运行中场景检查依赖 `project.godot` 的 `[autoload] MCPRuntimeProbe`。
  - `GODOT_MCP_BRIDGE_URL` 已 `setx` 到用户环境变量；`GODOT_MCP_GODOT_BIN` 只在 MCP 配置里设（`C:\Users\Administrator\.claude.json` → `mcpServers.godot.env`），无需额外 `setx`。
  - 服务端启动绑定端口失败只重试 3 次，改配置后必须重启会话才生效。升级时服务端与 addon 同版本一起换。
  - OpenCode 已配置：`C:\Users\Administrator\.config\opencode\opencode.json` → `mcp.godot`（命令 `C:\Users\Administrator\miniconda3\Scripts\godot-editor-mcp.exe`，环境变量同上，端口 9081）。改完重启 OpenCode 会话；先开 Godot 编辑器（插件会自动外连），否则 `godot_get_server_info` 报 `bridge.connected=false`。
  - 工具集默认只开 `core` + `inspection`，其余（`scene_edit`/`scripts`/`runtime`/`playtest` 等）要先 `godot_enable_toolset("...")`，否则报 "Tool ... is not enabled"。
- **.NET SDK**：本机 9.0.305，项目 TargetFramework 为 net8.0。
- **NuGet**：`Utopia/NuGet.config` 的 `godot-bundled` 源指向本机 `C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\GodotSharp\Tools\nupkgs`（存在）。Windows 直接 restore 正常，**没有** Linux 的 `NU1301` 陷阱，也不需要 `--no-restore`。Godot 升级时同步改这个路径。
- **Python（miniconda3）**：`C:\Users\Administrator\miniconda3\python.exe`（3.12.9，base 已装 Pillow）。它**不在**代理 shell 的 PATH 里：用全路径调用，或先 `conda activate base` / 把 miniconda3 加进 PATH。生成器与门禁脚本的 `-I` 参数保持原样（`python -I tools\...`）。`tools/build_assets.py` 需要 PIL（已满足），素材默认 `SRC` 是 `Y:\素材`——本机没有 Y:，从 `Utopia\` 执行前先 `set UTOPIA_ASSET_SRC=..\素材`（素材包在仓库根 `素材/`）。跑 `tools\ci.ps1` / `tools/ci.sh` 前先让 miniconda3 进 PATH：两个脚本里硬写 `python`，否则尺寸与覆盖率门禁会找不到解释器。
- 中文路径：本机 cmd 是 GBK 代码页，带中文的参数容易在转义/编码上出错；优先 PowerShell 或 Git Bash，或先 `cd` 到目标目录再执行。

## 常用命令（从 `Utopia\` 执行）

```bat
dotnet build Utopia.sln                 :: 全部工程 + analyzer（SIM0001-0004）
dotnet build Utopia.csproj              :: 只编 C# SimHost 桥

dotnet test tests\SimCore.Tests\SimCore.Tests.csproj
dotnet test tests\Game.Tests\Game.Tests.csproj
:: 单个测试（xUnit 名称过滤；测试名多为中文）
dotnet test tests\SimCore.Tests\SimCore.Tests.csproj --filter "FullyQualifiedName~Fp32Tests"

:: 性能用例（Category=Perf）默认不随全量跑（墙钟计时在满载/冷启动下假红，见需求池 E1）；显式跑：
dotnet test tests\SimCore.Tests\SimCore.Tests.csproj --filter "Category=Perf"

:: 数据表引用完整性校验（失败 = 非 0 退出）
dotnet run --project tools\ContentValidate\ContentValidate.csproj -- data

:: 完整 CI：content-validate → 尺寸门禁 → build+analyzer → 警告棘轮(4b) → 重复率棘轮(4c)
::          → 测试+覆盖率门禁（总 ≥70% / Mech ≥90%；性能用例默认不跑，UTOPIA_PERF=1 开启）→ Game.Tests
::          → Godot import + headless 冒烟 → 窗口截图冒烟(6b；无显示设备用 UTOPIA_SKIP_SHOTS=1)
powershell -ExecutionPolicy Bypass -File tools\ci.ps1
```

Godot（新增 `.gd` 的 `class_name` 或资源变更后必须先 import）：

```bat
"C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --path . --import
"C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" --path .
:: 自检：--rc-demo --village-demo --m3-demo --m2-demo --m1-demo --light-demo --pad-demo --load-demo --ui-demo
::       --drop-demo --weapon-demo --spawn-demo --dialogue-demo --water-demo --demo --input-demo --death-demo
:: 截图：-- --shot=C:\temp\shot.png
```

内容/素材生成（会改写 `data/`、`assets/`；句柄策略见下）：

```bat
python -I tools\gen_gather_content.py   :: 采集物/物品/掉落/配方 + 中文名
python -I tools\gen_farm_content.py     :: 作物/基因
python -I tools\build_assets.py         :: 图集 + gatherables.json（需 PIL；SRC 见上）
python -I tools\gen_asset_manifest.py   :: 重新扫描 素材/ 生成 ..\文档\素材清单.md（用量勾选清单）
```

`tools/write-v03-data.py`、`tools/patch-save-sources.py` 是一次性/幂等脚本，不要当日常生成器重跑。

## 架构

### 分层（依赖单向）

```
GDScript 表现层 src/Game/{main,world,entities,ui,input,audio,shared,assets}/*.gd
   ⇅ 只调用公开方法
src/Bridge/SimHost.cs（Godot Node：SimCore 宿主、快照、事件、存档、SDF 线程）
   → SimCore（纯 C#）
   → GameCore（纯 C# SDF/插值数学，只读 SimCore 契约）
```

- **SimCore** 是 30Hz 确定性模拟层：禁 float/double、`System.Random`、`DateTime`、Godot；分数用 `Fp32`（Q16.16），随机用 `RngStream`，时间只来自 tick。`tools/SimCore.Analyzers` 以 Error 强制（SIM0001–0004）。
- `SimCore.Mech` 只能引用 `Infra/Components/Content`，禁止引用 `Domain`；各 `Domain.*` 禁止互相引用，跨域只走事件总线。
- C# 表现层只剩 `SimHost.cs`；旧 C# 表现层在 `legacy/GameCSharp/`（不参与编译）。GDScript 只能调 SimHost 的公开方法，绝不持有 SimCore 对象。
- 昼夜光照在 `src/Game/world/Lighting.gd`（CanvasModulate 环境色 + 篝火/逻辑灯 PointLight2D）；世界色彩分级在 `src/Game/world/ColorGrade.gd`（CanvasLayer 1 全屏提饱和/提亮，HUD 在 CanvasLayer 2 不受影响）。地形图集与木地板取块见 `tools/build_assets.py` 的 `build_terrain_atlas()`。
- UI：素材包图集（`assets/ui/*_2x.png`）由 `tools/build_assets.py` 装配，区域常量与九宫格在 `src/Game/ui/UiKit.gd`；主菜单/暂停菜单/存档槽界面在 `src/Game/ui/MainMenu.gd`（打开时 `SimHost.set_sim_paused(true)`、禁用 `InputRouter`、隐藏 HUD）；背包/快捷栏/其余面板在 `src/Game/ui/Hud.gd`（`P` 玩家面板：种族/职业/等级/属性/被动/技能，数据来自 `SimHost.get_player_sheet_json()`），物品图标映射在 `src/Game/ui/ItemIcons.gd`。主菜单“新的冒险”分四步 **种族 → 职业 → 额外天赋 → 外观**，每步左右分栏（左选右详）；种族/职业范围由 `data/races|classes/*.json` 的 `player_selectable` 决定（`SimHost.get_player_choices_json()` 只输出 true，并附 `passives` id 列表供预览），介绍文本取同表 `description`；第 3 步从 `SimHost.get_passive_catalog_json()` 里排除纯负面诅咒与该种族/职业已带被动后随机抽 10 条、选 2 条（可换一批 1 次），经 `start_new_game_with(..., passiveA, passiveB)` → `SimEngine.GrantPassive`（0x103）挂上；外观选项在 `assets/characters/player_sprites.json`（handle 写入实体 `SpriteRef` 随存档保存）。世界在点击“开始冒险”后才创建，避免开场生成卡顿。
- 世界渲染：`WorldView.gd` 用 `SimHost.get_chunk_cells` 一次取整块地形数据（C# 内 `FillNaturalBase` 批量算自然基底），每帧最多建 1 块/6ms 预算；渲染半径 2 块、远处回收；采集物由 `DecorLayer.gd` 单 CanvasItem 批量绘制（不再每格 Sprite2D）。改动这些路径后先跑一次开场/移动，确认帧时间无长尖峰。
- 操作（Minecraft 式）：`InputRouter` 中 1–9/滚轮选择快捷栏（HUD 高亮，物品名称/耐久在鼠标悬停时显示），世界操作由选中物品门控——**左键单击 `BasicAttackNow(39)` 立即攻击一次、长按连续攻击**；长按采集/拆除玩家方块/收获，松开左键发 `StopAttack(38)` 停止平 A；右键使用食物药物书本/放置方块/播种/浇水/施肥/除虫/对话/抓捕；WASD 移动、Shift 翻滚。空手可拆玩家方块和采 T0，工具按 `tool_type`（镐/斧/铲）+ `tool_tier` 加速；T1+ 采集还校验工具类型。采集命令 `GatherPayload.ToolRef`：0 = 徒手，具体句柄 = 玩家选中工具，`0xFFFF` = AI/脚本按类型/等级自动最优（`ItemCore.BestToolFor`）；`GatheringCore` 校验等级/类型并扣选中工具耐久。玩家方块拆除成功后同样扣工具 1 点耐久。硬度/工具要求来自 `data/gatherables`（`hardness`/`tool_type`）与 `data/blocks`（方块 ID 表）；已移除 V/H/U/I/T/O/B/Z/X/空格 等旧操作键与点地移动/自动追击（P 现为玩家面板）。背包鼠标：左键拿起/放下，右键拿一半/放 1，拖拽每格放 1，Shift+左键在快捷栏↔背包快速移动，装备槽拖入装备/拖出卸下，点击面板外丢弃（左整堆/右 1 件）；槽位操作走 `ItemCore.TakeSlotJson/PlaceSlotJson/QuickMoveSlot/ReturnStackJson/DropStackJson`。
- 音频：`AudioDirector` 只对**玩家参与**的事件发声；非玩家命中的怪物/NPC 互殴与 NPC 农民收获静音（没有怪物移动音效）。金币音仅交易/合成/奖励，地面自动拾取是很轻的 pickup 且限频；新增事件音时务必按玩家/距离过滤，避免全局噪音。
- 城镇 NPC：M5 起开局按 `data/towns/village.json` 的 `npcs[]` 生成（商人/农民×2/守卫，村中心 (0,42)）；旧档读入后 `EnsureTownNpcs()` 补生成。`WorldContentEnabled` 默认关（测试基线不变），SimHost 开档前打开；`SpawnTownNpcs/RemoveTownNpcs` 仍保留给测试。
- 开档加载：点“开始冒险”/读档后 `MainMenu` 显示不透明加载进度条；`WorldView.begin_loading_prime()` 强制加载玩家周围 3×3 区块、逐帧建块并等 SDF 就绪（混合区块未就绪时先平铺兜底），`Main` 至少展示 1s、5s 超时后才 `_close_menu()`。不要绕过该流程直接开档，否则会重现“半屏黑”。
- 刷怪安全区与追击：`WorldCore.IsSpawnSafeChunk` 让世界原点区块不参与自然刷怪；野怪追击距离取 `races.max_chase_distance`（goblin 16 / ogre 24），锚点是 `CompAI.HomeX/HomeY`（随实体存档），超出后返回巢穴；宠物/NPC/队长单位不受限。
- 存档界面：槽位 1-5（槽 2 自动存档），读取/保存/删除 + 覆盖/删除二次确认；桥接口 `SimHost.get_save_slots_json()/delete_slot()`，槽摘要走 `SaveSystem.GetSlotInfo`（只读 meta）。UI 只依赖 `ISaveBackend`，后端见下方“存档”。
- 地面掉落：`CompGroundItem` 实体（ItemCore 所有）；击杀 0x12B 在死者格落物、玩家丢弃/采集满落到地面；`OnTickEnd` 同格自动拾取（30 tick 保护期、1 游戏日消失）；表现层 `GroundItemsView.gd`。`--drop-demo` 自检。
- 变异：`0x106 MutationChangeRequest`（Grant/Cure）+ `0x107 MutationCured`；药物使用走 `cure_item` 治愈变异并回滚来源属性/被动；调试授予 `SimHost.debug_grant_mutation`。
- 技能：`cast_time_ticks > 0` 走 CombatCore 读条（`PendingCast`，0x108 受伤打断）；战士 3 技能 + 武器技能轨（`items.weapon_skills`，`0x16B Equipped` 同步到 `CompSkills` 职业槽之后，最多 8 槽）；`--weapon-demo` 自检。
- 伤害类型：`data/damage_tags` + `data/damage_rules`（physical/magic/true × 防御标签，按行连乘）；状态可带 `damage_tag`（cold/hot/fever），CombatCore 按状态栈行序取首个标签传入 DamagePipeline。
- 材料/耐久：`items.material` / `items.durability`；库存栈带 `Durability`，武器平 A 与工具采集经 `0x16D` 扣耐久，归零移除并自动卸下。部件(parts)定义级已接线（`data/parts` 尚未提供），实例级材料未扩展。
- 自然刷怪：`biomes.spawn_rules` + EntityCore `TrySpawnWild`（120 tick/次、野生≤5、玩家 8–24 格、昼夜/距离过滤、加权 0x104）；`SimEngine.SetNaturalSpawnsEnabled` 默认关，SimHost 开启；`--spawn-demo` 自检。
- 对话/任务：`data/dialogues/*.json`（角色→对话树，节点/选项动作 close/trade/quest_accept/next）；`SimHost.get_dialogue_json` + `talk_to`(0x199)；HUD 对话框；任务链走 `data/quests`（chain/stages/prerequisites）。M5 起村庄 NPC 已生成，商人/农民/守卫对话可接主线与支线；任务板每日 3 条且类型不重复。
- 翻滚：`Shift` → C1 `DodgeRoll(33)`；WorldCore 3 格/每 3 tick，冷却 45 tick，启动施加 `status:immunity` 15 tick 无敌帧。
- 群系：`data/biomes/*.json`（7 群系，句柄 1-7）定义气候带/地面样式/采集物散布；`WorldCore.BiomeAt` 是种子纯函数（96 格随机群系单元 + 双八度域扭曲），`SampleClimate` 返回群系温/湿度带，`GetBlock` 按群系散布采集物；`SimHost.get_biome_field()/get_biome_catalog_json()` 供表现层按群系选 DLC 地面瓦片（温带随季节）。出生半径 120 格强制温带。
- M4 补全：每粒种子基因（物品栈 `genome`，播种继承/收获携带/存档）；耕地(block 82)/浇水壶/肥料/农药（0x144/0x145，命令 34/35）；基因 `cross_compat.locus_map` 跨种族映射；孵化器 `machine:incubator(9)` 自动孵化；任务队列优先级/失败回滚；`SquadOrderCell(36)` 任意目标格；`WeatherView.gd` 天气粒子+程序化环境声；巨魔王 Boss（race 3 / passive 10 / loot 78）与主线 4 环 + 3 个 NPC 对话树（quest 8-10 / dialogue 1-3）。
- M5 垂直切片：`data/towns/village.json`（4 NPC + 建筑）与遗迹巢穴 Boss；60 成就（`AchievementCore`，0x1D1，J 面板两列）；12 动态委托（每日 3 条、类型不重复）+ 8 支线；`classes.stat_growth.per_level` 等级成长；开局木剑自动装备 + 9 格快捷栏（1–9/悬停名称/耐久条）；成就 toast/音效 + 村庄/巢穴地标提示；`--village-demo` 自检。
- 派系代码层：可选 `data/factions/*.json`（缺省=无派系）；`act_deltas` 行为→声望、`hostile_threshold` 敌视、`0x18A`、`morality.factions` 存档、NPC `CompNpc.FactionRef`、守卫按派系声望追击；`get_factions_json`。**数据待填**。
- 多城镇代码层：可选 `data/towns/*.json`（缺省=单城镇 1）；每城镇独立库存/价格/派系/每日清单；C1 `TradeAtTown(37)`；订单按城镇撮合；商店按最近城镇；`economy.towns` 存档。**数据待填**。
- 效用 AI 代码层：可选 `data/brains/*.json`（缺省=旧 AI）；角色/种族绑定、`vision`、6 权重（combat/guard/farm/gather/flee/wander）；AICore 写入 `CompUtility` 并按权重决策。**数据待填**。
- NPC 作息/小队：可选 `data/schedules/*.json`（工作时段/归家）；NPC 队长给队员下发攻击/跟随/农活任务（0x191/0x190）；任务队列劳动。**数据待填**。
- 物品部件：可选 `data/parts/*.json` + `items.parts` 引用；部件 `stat_contrib` 构建期合并进物品 `StatContrib`（定义级；实例级材料待扩展）。**数据待填**。
- 存档：`SimHost` 使用 `CompositeSaveBackend`（SQLite 主 + 旧 JSON 读兜底）；`SqliteSaveBackend` 每槽 `meta.db` + `region.rcg`；`DirectoryBackupStore` 按槽位目录打包。Region 仍为 JSON-zlib 简化格式。
- 平衡：`tools/BalanceSim` 无头批量战斗（胜率/平均 tick；`--probe` 采样世界生成比例）。
- 打磨：`BlockIds.Water=83`（不可通行）/`Sand=84`（沙滩）；`data/worldgen/default.json` + `biomes.weight/terrain_weights` 数据驱动海/河/湖/石地/水塘/沙滩；石地低频成片、周期连通河流、出生 24 格干燥半径；`NearWater` 半径 3 湿度 +1、作物免浇水；灌溉机 `water_intake_radius` 需近水；`WorldView` 水/沙滩纹理 + 雨天积水/水面雨滴；同质区块跳过 SDF。

### 模拟循环（顺序即 ABI）

`SimEngine.Tick()`：

```
Arena.Reset → 消费 C1 命令
→ World(1) → Survival(2) → Gathering(3) → AI(4) → Combat(5)
→ Farm(6) → Breed(7) → Auto(8) → Economy(9) → Morality(10) → Quest(11) → Achievement(12)
→ TriggerDispatcher.PeriodicScan → TickEnd(0x001) → ItemCore.FlushPendingTransfers → C2 快照 → tick++ → 自动存档检查
```

新系统只能追加到固定位置；调整顺序会改变确定性基线。

### 通道与事件

- **C1 命令**：`SimCommand` 入队，tick 开始统一消费；入队不校验，目标域校验并丢弃非法命令（不崩溃）。
- **C2 快照**：`SimSnapshot` SoA 数组，每 tick 末产出；GDScript 经 `SimHost.get_snapshot()` 读取并插值。
- **C3 事件**：事实事件由 EventBus 同步派发；tick 末序列化为 JSON 批交给表现层（有界）。事件 ID 按域分段（`技术设计/01 §1.7`）；新增事件必须落在所属域段内。
- 域间写走定向请求事件（C5），事实广播走 C6；`TickArena` 载荷只在当前 tick 有效。

### 内容数据与句柄（存档兼容关键）

- `data/` 全部 JSON 由 `ContentDB.Load` 加载 → 句柄化 → 引用校验；任何错误 = 启动失败。`content-validate` 走同一代码路径。
- 句柄为 `ushort`/`uint`，**1 起连续、0 无效**。显式 `"handle"` 优先（旧内容已冻结）；无显式 handle 的行按 ID 序数升序占用剩余最小句柄。新增内容必须分配在末尾，绝不能重排/复用。
- 新增物品/采集物/掉落/配方用 `tools/gen_gather_content.py` 或显式 `handle`；`ContentDBTests.句柄连续_无空洞` 会守护。旧存档依赖句柄稳定。
- 优先数据驱动：新增一条内容通常只加 JSON（Schema 见 `技术设计/05`），不要为单条内容改代码。
- 工具/硬度：`items.tool_type`（pickaxe/axe/shovel）+ `gatherables.tool_type/hardness` + `data/blocks`（按 `BlockIds` 的方块硬度表）；挖掘耗时在 `InputRouter._mine_ticks`，T1+ 类型门槛在 `GatheringCore`。

### 存档

- `SaveSystem`：schema v2，按域分节，原子写 + 校验和 + 备份轮转；读档失败回退备份。
- 域状态通过 `ISaveSource.WriteSave/LoadSave` 接入；新域不接入就不会入档。
- `SimHost` 使用 `user://saves`、槽位 1–5，并启用每半个游戏日自动存档（槽 2）。
- Region 文件只存地形差异；机器/作物等结构化状态在 meta 存档中。

### 确定性测试与门禁

- 夹具：固定种子 + `tests/SimCore.Tests/Determinism/scripts/m0_combat.txt` + N tick → SHA256，与同目录 `baseline.sha256` 比对。
- **预期改动导致哈希漂移**：更新 `baseline.sha256`，并在同目录 `README.md` 追加日期、新哈希、原因；不要静默重录。
- 覆盖率：SimCore 总行 ≥70%，`SimCore.Mech` ≥90%（`tools/check_coverage.py`）。性能测试用 `[Collection("PerfSerial")]` 串行执行。
- 测试目录：`Infra/`、`Mech/`、`Domain/`（含跨域集成）、`Determinism/`、`Save/`。

## 代码约定

- 注释、文档、测试名均为中文；新代码保持相同风格。
- 改数据/行为参数先跑 `content-validate` 与相关测试；改模拟逻辑后跑 SimCore 全量测试并检查确定性基线。
