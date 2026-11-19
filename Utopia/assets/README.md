# Utopia 素材

由 `tools/build_assets.py` 从仓库根的 `素材/` 原始压缩包生成(可重复执行；非默认路径用环境变量 `UTOPIA_ASSET_SRC` 覆盖);
采集内容数据由 `tools/gen_gather_content.py` 生成。**请勿再分发原始素材包**。

原始素材的完整清单(每个文件是否已用)见 `../../文档/素材清单.md`,
由 `../tools/gen_asset_manifest.py` 扫描 `素材/` 生成。

## 贴图

| 路径 | 来源 | 说明 |
|---|---|---|
| `terrain/terrain_atlas.png` | Cute Fantasy 全家桶 | 608×16,38 个 16px 瓦片:温带草地底色 `Grass_1~4_Middle`(四套色系:标准绿/亮绿/橄榄/冷青,纯色无缝)、草丛点缀 `Grass_Tiles_1~4 (5,9)/(6,9)/(7,9)`(每色系 3 个,键出底色后按世界格哈希稀疏叠加)、鹅卵石 `Cobble_Road_1 (1,1)+旋转`(石砖/挖空石地)、木地板内部块 `Grass_Tiles_1 (9,7)`×2、岩壁 `Stone_Cliff_1_Tile (2,3)+180°`(天然不可通行石区;勿用 (1,3)/(3,3) 边缘带缝、(2,4) 底边带草须);群系地面×16:沙漠 `Desert_Cliff_Tiles_1 (11,5)`+`Desert_Grass (0,3)/(1,3)`、蘑菇地 `ShroomLands_Grass_Green_Tiles (1,1)+(0,3)/(2,3)`、火山 `Volcano_Tiles (12,3)+(5,6)/(4,7)`、雪原 `Christmass_Grass (5,4)+(0,3)/(1,3)`、秋林 `Autumn_TileSet (2,3)+(0,3)/(1,3)`、遗迹 `Dungeon_1 (10,0)`;勿用草地 `(8,7)`(带暗边的左缘块,平铺会有竖缝) |
| `terrain/gatherable_atlas.png` | Cute Fantasy(+ShroomLands/Volcano) | 采集物图集:76 种采集物(树木/作物/矿石/花草/蘑菇/蜂巢/鸟巢/DLC 珍稀) |
| `terrain/gatherables.json` | 构建生成 | 地形 ID → 图集区域/中文名/工具等级/散布基底 |
| `characters/swordman.png` | Cute Fantasy Characters | 玩家外观·剑士;48px 帧,6 列 × 13 行 |
| `characters/spearman.png` / `archer.png` / `templar.png` | Cute Fantasy Characters | 玩家外观·枪兵/弓箭手/圣殿骑士;48px 帧 |
| `characters/orc_archer.png` | Cute Fantasy Characters | 玩家外观·兽人弓手;48px 帧 |
| `characters/goblin.png` | Cute Fantasy Characters | 哥布林(怪物/玩家外观);32px 帧,6 列 × 13 行 |
| `characters/goblin_spearman.png` | Cute Fantasy Characters | 玩家外观·哥布林枪兵;48px 帧 |
| `characters/player_sprites.json` | 手工维护 | 开档外观列表:handle 稳定(写入存档)、名称、贴图路径 |
| `lang/items_zh.json` | 内容生成 | 新增物品中文名(表现层 GameText 叠加) |
| `lang/gatherables_zh.json` | 内容生成 | 采集物中文名(构建图集时并入元数据) |

## 音频

| 路径 | 来源 | 说明 |
|---|---|---|
| `audio/*.wav` | Ninja Adventure Asset Pack | 打击/砍伐/采矿/火球/金币/拾取/升级/死亡音效 |
| `audio/theme.ogg` | Ninja Adventure Asset Pack | 背景音乐 |

## 字体

| 路径 | 来源 | 说明 |
|---|---|---|
| `fonts/CuteFantasy-5x9.ttf` | Cute Fantasy UI | 像素字体(ASCII;中文由 SystemFont 兜底) |

## UI(2026-10-29)

全部来自 `Cute_Fantasy_UI.zip`,由 `build_assets.py` 按 2x 最近邻放大输出 `*_2x.png`(UI 统一按 2 倍像素绘制):

| 路径 | 用途 |
|---|---|
| `ui/ui_premade_2x.png` | 预制背包 5×5 格 / 快捷栏 5 格 / 金币-攻击-护甲三属性条 / 单格图块 |
| `ui/book_ui_2x.png` | 书页细边框九宫格(棕/绿/蓝/红/灰),所有面板边框 |
| `ui/ui_buttons_2x.png` | 灰/棕等按钮三态(普通/悬停/按下);主菜单与暂停菜单按钮 |
| `ui/ui_icons_2x.png` | 16px 图标(金币/剑/盾/工具/食物/药水/书…),物品图标兜底 |
| `ui/ui_bars_2x.png` | 血蓝/经验条(备用) |
| `ui/ui_frames_2x.png` / `ui_selectors_2x.png` / `ui_sliders_2x.png` | 方形边框 / 选择角标 / 滑条(备用) |
| `ui/ui_ribbons_2x.png` / `ui_pop_up_2x.png` / `ui_button_icons_2x.png` / `ui_loading_icon_2x.png` | 缎带 / 弹窗 / 按钮图标 / 加载图标(备用) |

- 格子/面板区域常量集中在 `src/Game/ui/UiKit.gd`(坐标均为 2x 图集像素);素材更新后重新运行 `build_assets.py` 即可。
- 物品 → 图标映射见 `src/Game/ui/ItemIcons.gd`(作物种子/成熟帧 → 作物图集,木材/矿石/蜂巢等 → 采集物图集,其余按类别用 UI 图标)。

## 采集物图集

- 76 个采集物与 `data/gatherables/*.json` 一一对应;构建脚本会校验缺失贴图并失败。
- 每个贴图底部中心锚定:树干/作物根部落在格底,树冠向上覆盖相邻格。
- 图集单元 96×96,16 列;元数据含精确 `rect`、`ox/oy`、可选 `tint`。
- 石基底矿脉/巨岩只散布在石地(UI 采用自然基底回填,采空后仍是石地)。

## 资源包（阶段 1）

表现层资产访问已统一走 `AssetManager`（逻辑键见 `src/Game/assets/AssetKeys.gd`）。资源包只能替换本目录下的表现资产，`data/` 内容数据与存档不可换。

- 默认包：`res://assets`（本目录）；玩家包：`user://packs/<id>/`（目录或 zip）。
- 优先级：`user://settings.json` 的 `resource_packs` 数组顺序，靠上优先；默认包永远垫底。启动选定、重启生效。
- 包结构：目录镜像逻辑键空间，只放想覆盖的文件；缺键回退默认。
  - `pack.json`：`{ "format_version": 1, "name": "...", "description": "...", "icon": "pack.png" }`
  - `terrain/atlas.png`（地形图集，整张覆盖）
  - `terrain/gatherable/<block_id>.png`、`terrain/crop/<handle>/seed|mature.png`（条目级覆盖）
  - `ui/premade.png`、`ui/icons.png` …（UI 图集）
  - `entity/swordman.png`（角色动画表）
  - `icon/item/<string_id>.png`（物品图标）
  - `audio/<name>.wav` / `audio/theme.ogg`（音效/背景乐）
  - `font/main.ttf`、`lang/<name>.json`
- 校验：`format_version` 过高、`pack.json` 缺失/损坏、文件缺失均告警并回退默认，不会导致启动失败。
- 约束：资源包不能新增内容/句柄；`entity/player_sprites` 的 handle 映射默认只读。

授权(Cute Fantasy / Ninja Adventure):可用于商业或非商业游戏、可修改、**不可再分发或转售素材本身**。
