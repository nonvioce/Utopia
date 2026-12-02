# N-014a PhaseMap 最小验证（离线烘焙 + 数值自测）

> 日期：2026-12-02　分支：`wip/n014-auto`　状态：**工具已落袋、数值验收通过、未接入任何场景**
> 结论先行：**建议接入（P1）**。三组硬指标全部达标，移植成本已被本轮吃掉；接入前只剩「真机 shader 编译 + 一次实景叠加」这一小步。

## 1. 参考仓库核实

| 项 | 值 |
| --- | --- |
| 上游项目 | `rhinoc/xprite-phase` |
| 本地抓取路径 | `/opt/data/cache/scratch/xprite-phase-ref` |
| 核实 commit | `62b3927b11d116ebf3db7c1cfb7458b2dd6cf308`（2026-11-29，`docs: add Xprite ecosystem cross-links and blog demo links`） |
| 许可证 | MIT，`LICENSE` 首行 `MIT License`，`Copyright (c) 2026 rhinoc` |
| 移植来源文件 | `shaders/godot/phase_surface.gdshader` |
| 我们的落点 | `Utopia/tools/phase_bake.py`（烘焙器）、`Utopia/shaders/env_phase.gdshader`（surface shader） |

协议与上游一致：R = 连续到达 rank（0 = 永不覆盖），G = 2.5D 法线色调档 0..4，B = bitflags（bit0-2 离散阶段、bit4 暗描边外抬、bit5 雪帽、bit6 悬挑垂挂），A = 有效掩码。

## 2. 与上游的适配差异

1. **tile 化**：上游按整张 sprite/图层烘焙；我们对任意矩形裁剪块（`--rect x,y,w,h`，越界自动裁剪）独立烘焙，便于直接落到地形瓦片与采集物 atlas 子图。
2. **单层**：本轮只做一层（地面或单个物件），不建立上游的 layer G-buffer，也不做跨图层 footprint / shoreline / incident-occlusion 耦合。
3. **不跨层**：`env_phase.gdshader` 与基色纹理共用同一 UV，phase_map 与基色一一对应；不读取邻层高度或其它图层相位。
4. **依赖面**：只用 PIL + 标准库，显式禁止 numpy（NAS 无 numpy/pip），因此数值路径全部是可读的 Python 标量循环。
5. **遮挡深度是像素常量**：`PRESETS.snow.occlusion_depth = 3`（像素），不是按图像比例。先放大再烘焙会改变遮挡带占比（见 §4.3 注意事项）。

## 3. 交付物

| 文件 | 行数 | 说明 |
| --- | --- | --- |
| `Utopia/tools/phase_bake.py` | 819 | 离线烘焙器 + `--selftest` |
| `Utopia/tools/phase_bake_test.py` | 202 | 9 条数值验收（①顺滑推进 ②悬挑遮挡 ③迎风/背风） |
| `Utopia/shaders/env_phase.gdshader` | 66 | 上游 Godot surface shader 的单层移植，未挂任何材质/场景 |

预览图（工作区外，供 PM 看）：`/opt/data/cache/scratch/n014a-shots/`
`ground_preview_p0.50.png`、`tree_preview_p0.50.png`、`tree.phase.png`、`ground.phase.png`。
烘焙产物在 `Utopia/artifacts/n014a/{ground,tree}/`（`artifacts/` 已 gitignore）。

## 4. 实测（本机真跑，原样摘录）

环境：Linux aarch64，`python3 -I`，PIL 可用，无 numpy、无 godot。以下全部在 `Utopia/` 下执行。

### 4.1 烘焙器自测

`python3 -I tools/phase_bake.py --selftest`

```
PASS ground monotonic  [0, 0, 1, 1, 6, 26, 45, 77, 108, 130, 139, 162, 204, 234, 247, 255, 256, 256, 256, 256, 256]
PASS ground smooth steps>=12  steps=14
PASS transparent all zero
PASS transparent coverage 0
PASS 1x1 no crash
PASS overhang band exists  band=60
PASS overhang band uncovered at p=0.5  covered=0/60
PASS wind centroid opposite  d=(-7.52,8.01)
SELFTEST OK
```

### 4.2 数值验收（9/9）

`python3 -I tools/phase_bake_test.py`

```
== N-014a PhaseMap 数值验收 ==
地面输入 32x16 mode=ground opaque=512
PASS ① 顺滑推进 [ground 32x16]  总覆盖=512 单调=True 最大增量=67(13.1% of total) 非零档=15 最小非零增量=1
     p=0.00..1.00 覆盖序列: 0 0 1 3 17 48 93 146 182 215 282 344 396 462 501 511 512 512 512 512 512
树输入 rect=(321, 121, 30, 69) 30x69 mode=object opaque=1181 occluded=184 eligible=670
PASS ① 顺滑推进 [tree 30x69]  总覆盖=670 单调=True 最大增量=94(14.0% of total) 非零档=19 最小非零增量=2
     p=0.00..1.00 覆盖序列: 0 94 138 196 224 261 305 340 395 432 472 504 541 575 600 618 632 649 668 670 670
PASS ② 悬挑下方 p=0.5 覆盖率 [tree birch_big]  遮挡带=184 覆盖=0 (0.00%)
PASS ② 悬挑下方 p=0.5 覆盖率 [synthetic arch]  遮挡带=60 覆盖=0 (0.00%)
PASS ② bit6 垂挂物合法性 [tree]  bit6=11 非法=0
PASS ③ 迎风/背风差异 [tree birch_big]  p=0.5 覆盖 135=39.97%(N=472) 315=27.27%(N=322) 差=12.70pp 重心135=(13.06,38.87) 315=(18.03,30.83) 沿风向相反=True
PASS ③ 迎风/背风差异 [synthetic arch]  p=0.5 覆盖 135=35.45%(N=207) 315=23.63%(N=138) 差=11.82pp 重心135=(12.10,20.37) 315=(20.30,13.55) 沿风向相反=True
参考 oak_big（不判定）: p=0.5 135=19.89% 315=17.18% 差=2.71pp
PASS 鲁棒性 全透明 8x8  phase 全 0
PASS 鲁棒性 1x1  phase len=1

== 汇总: 9/9 通过 ==
```

### 4.3 两组真实烘焙

**地面**

```
python3 -I tools/phase_bake.py --input assets/terrain/terrain_atlas.png \
  --rect 0,0,32,32 --preset snow --wind-angle 135 --out-dir artifacts/n014a/ground
```

```
note: rect 越界已裁剪 -> 0,0,32,16 (原图 768x16)
phase: artifacts/n014a/ground/terrain_atlas.phase.png  (32x16, mode=ground, opaque=512, occluded=0, eligible=512)
coverage: p=0.10:1 p=0.30:93 p=0.50:282 p=0.70:501 p=0.90:512
```

> `terrain_atlas.png` 实际高度只有 16 px，请求的 `32x32` 被工具按设计裁剪为 `32x16`；输出尺寸与覆盖统计均按裁剪后区域计。

**树**（`gatherables.json` 中 `gatherable:birch_big`，`rect = [321,121,30,69]`）

```
python3 -I tools/phase_bake.py --input assets/terrain/gatherable_atlas.png \
  --rect 321,121,30,69 --wind-angle 135 --scale 2 --out-dir artifacts/n014a/tree
```

```
phase: artifacts/n014a/tree/gatherable_atlas.phase.png  (60x138, mode=object, opaque=4724, occluded=386, eligible=2077)
coverage: p=0.10:328 p=0.30:721 p=0.50:1163 p=0.70:1623 p=0.90:2027
```

> 注意：`--scale` 是**先在像素上最近邻放大、再烘焙**，而遮挡深度是固定 3 px。所以 2× 预览的 `occluded=386` 不等于原生 `184×4=736`，`eligible` 也不能直接按面积换算。需要与 9/9 用例对齐的数字请用原生 1×（即 §4.2 的 30×69）；2× 只用于看图。

### 4.4 工程门禁

```
python3 -I tools/check_size.py
size: 366 文件 / 3289 函数, 存量超标 0 文件
size OK
```

```
dotnet build Utopia.csproj -v m
Build succeeded.
    0 Warning(s)
    0 Error(s)
```

（本批未改 C#；build 只用于确认新增 Python/shader 未连带弄坏工程。）

## 5. 三条验收结论

1. **顺滑推进成立**：地面 15 个非零档 / 14 个可见步进，最大单步 13.1%；树 19 个非零档，最大单步 14.0%；两者覆盖序列严格单调，最小非零增量分别为 1 和 2。没有「前 90% 不动、最后一下全白」的阶梯感。
2. **悬挑下方不误覆盖**：p=0.5 时，真实树 184 个遮挡像素覆盖 **0**，合成拱形 60 个遮挡像素覆盖 **0**；bit6 垂挂标记 11 个，全部合法（0 非法）。雪不会穿过树冠落到树下。
3. **迎风/背风确实分侧**：p=0.5 时树 135° 侧 39.97%（N=472）对 315° 侧 27.27%（N=322），差 **12.70pp**，两侧重心沿风向相反；合成拱形差 **11.82pp**，方向一致。参考用的 `oak_big` 只差 2.71pp，说明该指标对轮廓形状敏感，不是恒定偏置。

## 6. 接入 / 砍

**接入（P1）**。三组硬指标全过，且工具、shader、数值自测都已落袋；继续投入的边际成本只剩「Godot 真机编译 shader + 一个物件/一块地面实景叠加对照」，风险主要是视觉调色而非算法。建议下一步单开一个小批次做真机验证，不要在本分支直接挂场景。

## 7. 遗留与未做

- **shader 未在真机编译**：本机无 godot，`env_phase.gdshader` 只做了静态移植；真机画面走 Windows/CI 验证。
- **季节/灾害阶段顺序未实现**：当前只有 `snow` 一个 preset。后续按「积雪 → 青苔/雨渍 → 焦痕」的顺序扩展色带与 mask 规则，本轮不写。
- **单层边界**：不跨图层耦合，地面与物件各自独立烘焙；跨层遮蔽、岸线、足迹等上游能力不在本轮范围。
- **`--scale` 语义**：放大后再烘焙会改变像素级遮挡统计（见 §4.3），后续若要把高分辨率预览当数值证据，应改成「先烘焙后放大」或把遮挡深度按比例缩放。
- **调色未调**：`SNOW_TONES` 只是可读的参考色，未做美术验收。
