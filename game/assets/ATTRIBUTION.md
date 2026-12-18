# 素材归属

本目录只包含本项目当前需要的 Cute_Fantasy / Kenney 素材子集，来源为仓库外
`素材/` 目录中的压缩包，由 `tools/extract_assets.py` 解包/裁切生成。

## Cute Fantasy

- 作者：Kenmi
- 包名：Cute Fantasy RPG（Premium Version）
- 来源：https://kenmi-art.itch.io/cute-fantasy-rpg
- 许可要点（摘自原包 `read_me.txt`）：
  - 可用于商业或非商业项目；
  - 可以修改素材；
  - **不得再分发或转售**，修改后也不行。

## Cute Fantasy UI

- 作者：Kenmi
- 包名：Cute Fantasy UI
- 来源：https://kenmi-art.itch.io/cute-fantasy-rpg
- 许可：同上（随 Cute Fantasy 系列发布）。

## Cute Fantasy Icons（Farming）

- 作者：Kenmi
- 包名：Cute Fantasy Icons · Farming
- 来源：https://kenmi-art.itch.io/cute-fantasy-rpg
- 许可：同上（随 Cute Fantasy 系列发布）。
- 用途：种子选择面板的作物图标（`ui/farming_icons.png`）。

## Kenney · RPG Audio

- 作者：Kenney Vleugels（Kenney.nl）
- 包名：RPG Audio
- 来源：https://kenney.nl/assets/rpg-audio
- 许可：Creative Commons Zero（CC0，https://creativecommons.org/publicdomain/zero/1.0/）。
  可用于个人或商业项目；署名非强制，本项目仍在此标注作者与来源。
- 用途：UI 点击、收获、金币、失败四条短音效；原始包为 52 个 ogg，
  只提取本批需要的 4 个，见下表。Godot 4.7.2 arm64 headless 的 ogg 导入会崩溃，
  因此用 ffmpeg 转成 44.1kHz / 单声道 / PCM16 wav 后随仓库分发。
- 说明：该包实际只有 51 条短音效与 26s `Preview.ogg` 试听拼盘，没有音乐曲目或
  雨声/环境音；循环 BGM 与雨声改取自下方 Ninja Adventure（CC0），已在
  `docs/待确认.md` 中请老板确认素材口径。

## Ninja Adventure（CC0，音乐与雨声）

- 作者：Pixel-boy、AAA
- 包名：Ninja Adventure Asset Pack
- 来源：https://pixel-boy.itch.io/ninja-adventure-asset-pack
- 许可：Creative Commons Zero（CC0，https://creativecommons.org/publicdomain/zero/1.0/）。
- 用途：白昼/夜晚循环 BGM 与雨天环境音（第 59 批）。
- 转换：源包 ogg/wav 经 ffmpeg 转 PCM16 wav（BGM 22050Hz 立体声，雨声 22050Hz 单声道），
  Godot `.wav.import` 设 Forward 循环。

## Fusion Pixel Font（中文字体）

- 作者：TakWolf
- 项目：https://github.com/TakWolf/fusion-pixel-font
- 文件：`fonts/FusionPixel-12px-zh_hans.woff2`、`fonts/FusionPixel-OFL.txt`
- 许可：SIL Open Font License 1.1。许可允许随软件打包、嵌入、再分发；
  完整版权声明与许可文本已随字体保存在 `fonts/FusionPixel-OFL.txt`。
- 用途：HUD 全局默认字体（`assets/ui/FunfunTheme.tres`），替代只有 ASCII 的
  旧像素字体，保证中文文案不出现「囗」方块。

## 本目录使用的文件

| 文件 | 原始路径 |
|---|---|
| `tiles/grass.png` | `Cute_Fantasy/Tiles/Grass/Grass_1_Middle.png` |
| `tiles/farmland.png` | `Cute_Fantasy/Tiles/FarmLand/FarmLand_Tile.png` |
| `tiles/farmland_wet.png` | `Cute_Fantasy/Tiles/FarmLand/FarmLand_Wet_Tile.png` |
| `tiles/road.png` | `Cute_Fantasy/Tiles/Cobble_Road/Cobble_Road_1.png`（第 12 批起场景不再使用，保留导出） |
| `tiles/path_blob.png` | `Cute_Fantasy/Tiles/Grass/Grass_Tiles_1_Blob_TEST.png`（土路/草地过渡砖） |
| `tiles/water.png` | `Cute_Fantasy/Tiles/Water/Water_Tile_1.png` |
| `crops/crops.png` | `Cute_Fantasy/Crops/Crops.png` |
| `crops/crops2.png` | `Cute_Fantasy/Crops/Crops_2.png` |
| `decor/tree_small.png` | `Cute_Fantasy/Trees/Small_Oak_Tree.png` |
| `decor/flowers.png` | `Cute_Fantasy/Outdoor decoration/Flowers.png` |
| `buildings/barn.png` | `Cute_Fantasy/Buildings/.../Barn/Barn_Base_Red.png` |
| `buildings/house.png` | `Cute_Fantasy/Buildings/.../House_1_Wood_Base_Red.png` |
| `buildings/house2.png` | `Cute_Fantasy/Buildings/.../Houses/Wood/House_2_Wood_Base_Red.png` |
| `buildings/coop.png` | `Cute_Fantasy/Buildings/.../Unique_Buildings/Coop/Coop_Base_Red.png` |
| `buildings/shed.png` | `Cute_Fantasy/Buildings/.../Unique_Buildings/Shed/Shed_Base_Red.png` |
| `buildings/silo.png` | `Cute_Fantasy/Buildings/.../Unique_Buildings/Silo/Silo.png` |
| `buildings/windmill.png` | `Cute_Fantasy/Buildings/.../Unique_Buildings/Windmill/Windmill.png` |
| `buildings/stall.png` | `Cute_Fantasy/Buildings/.../Unique_Buildings/Stalls/Market_Stalls.png` 裁切 (0,0–48,48) |
| `actors/farmer.png` | `Cute_Fantasy/NPCs (Premade)/Farmer_Bob.png` |
| `actors/farmer_buba.png` | `Cute_Fantasy/NPCs (Premade)/Farmer_Buba.png` |
| `actors/visitor_katy.png` | `Cute_Fantasy/NPCs (Premade)/Bartender_Katy.png` |
| `actors/visitor_chloe.png` | `Cute_Fantasy/NPCs (Premade)/Chef_Chloe.png` |
| `animals/chicken.png` | `Cute_Fantasy/Animals/Chicken/Chicken_01.png` |
| `animals/cow.png` | `Cute_Fantasy/Animals/Cow/Cow_01.png` |
| `ui/farming_icons.png` | `Cute_Fantasy_Icons_Farming/16x16/Farming_all_16x16.png` |
| `ui/icons.png` | `Cute_Fantasy/Icons/Outline/Food_Icons_Outline.png` |
| `ui/other_icons.png` | `Cute_Fantasy/Icons/Outline/Other_Icons_Outline.png` |
| `ui/resources_icons.png` | `Cute_Fantasy/Icons/Outline/Resources_Icons_Outline.png` |
| `ui/premade.png` | `Cute_Fantasy_UI/UI/UI_Premade.png` |
| `ui/panel.png` | `UI_Premade.png` 裁切（112,112–224,128） |
| `ui/font.ttf` | `Cute_Fantasy_UI/Fonts/CuteFantasy-5x9.ttf` |
| `fonts/FusionPixel-12px-zh_hans.woff2` | 归档项目 `Funfun/assets/fonts/`（Fusion Pixel 12px zh_hans） |
| `fonts/FusionPixel-OFL.txt` | 同上（SIL OFL 1.1 许可文本） |
| `audio/click.wav` | `Kenney_RPG_Audio_CC0/Audio/metalClick.ogg`（转 PCM16 wav） |
| `audio/harvest.wav` | `Kenney_RPG_Audio_CC0/Audio/knifeSlice.ogg`（转 PCM16 wav） |
| `audio/coin.wav` | `Kenney_RPG_Audio_CC0/Audio/handleCoins.ogg`（转 PCM16 wav） |
| `audio/fail.wav` | `Kenney_RPG_Audio_CC0/Audio/doorClose_2.ogg`（转 PCM16 wav） |
| `audio/bgm_day.wav` | `Ninja Adventure - Asset Pack/Audio/Musics/31 - Sunny.ogg`（转 PCM16 wav，循环） |
| `audio/bgm_night.wav` | `Ninja Adventure - Asset Pack/Audio/Musics/5 - Peaceful.ogg`（转 PCM16 wav，循环） |
| `audio/rain.wav` | `Ninja Adventure - Asset Pack/Audio/Sounds/Ambient/Rain.wav`（转 PCM16 wav，循环） |

## 第 8 批动画资源

本批**没有新增素材文件**，动画全部复用上表图集：

- 工人/游客行走与待机：`actors/farmer*.png`、`actors/visitor_*.png`
- 动物待机呼吸/吃草：`animals/chicken.png`、`animals/cow.png`
- 风车叶片旋转：`buildings/windmill.png` 的叶片区域（`69,14–123,68`）
- 烟囱烟团：运行时用代码生成 16×16 软圆，不落盘、不新增外部素材

> 仅用于本项目；请勿把本目录素材单独再分发。
