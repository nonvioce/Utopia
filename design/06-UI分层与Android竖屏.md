# 06 UI 分层与 Android 竖屏

## 1. 分层

```text
UI (CanvasLayer, layer=10)
└─ Hud (Control, 全屏)
   └─ SafeMargin (MarginContainer) ← 安全区适配
      ├─ TopBar (PanelContainer)
      │  ├─ GoldLabel（金币变化时额外飘 +/- 数字）
      │  ├─ DateLabel
      │  ├─ WeatherIcon + WeatherLabel
      │  ├─ SeasonLabel
      │  └─ SpeedButton + PauseButton
      ├─ NoticeLabel (通知队列，逐条显示，互不覆盖)
      ├─ InfoPanel (选中地块时显示)
      │  ├─ TitleLabel（地块坐标 / 作物名）
      │  ├─ StateLabel（阶段/成熟/水分）
      │  └─ ValueLabel（预估售价/产量，取 Rules）
      └─ ActionBar (PanelContainer, 底部)
         ├─ TabsRow（操作 / 仓库 / 种子）
         ├─ ActionRow
         │  ├─ CurrentSeedButton（打开种子面板）
         │  ├─ PlantButton / WaterButton / HarvestButton / SellButton
         ├─ WarehousePanel（UI/WarehousePanel.cs）
         │  ├─ WarehouseHeader（估值/选中作物/单价 + 「卖 1」「卖光」）
         │  └─ WarehouseGrid（4 列：作物图标 + 数量，数量取 Rules.Inventory）
         └─ SeedPanel（Cute Icons 图标按钮，点击切换当前种子）
```

## 2. 设计分辨率与拉伸

`project.godot`：

```ini
[display]
window/size/viewport_width=1080
window/size/viewport_height=1920
window/stretch/mode="canvas_items"
window/stretch/aspect="expand"
window/handheld/orientation=1   # portrait
```

- 所有 UI 用锚点 + 容器布局，不写死绝对坐标。
- 文字尺寸以 1080 宽为基准；按钮最小点击区域 96×96（约 9mm）。

## 3. 安全区

`SafeArea.cs`（挂在 `SafeMargin`）：

- 读取 `DisplayServer.GetDisplaySafeArea()`，换算成设计分辨率下的边距。
- 设置 `MarginContainer` 的 `margin_left/top/right/bottom`。
- 桌面/headless 下安全区为全屏，不额外留白。
- 刘海/挖孔屏：顶部至少留 24 px，底部至少留 24 px。

## 4. 顶部栏

| 元素 | 数据来源 | 刷新 |
|---|---|---|
| 金币 | `Wallet` / `Rules.Economy.Gold` | `GoldChanged`；HUD 自己记录上一值算飘字 |
| 日期 | `sim.Date`（年/月/周/时:分，显示 +1） | `DateChanged` |
| 季节 | `sim.Date.SeasonIndex` → `Content.Calendar.Seasons` | `DateChanged` |
| 天气 | `WeatherState.WeatherHandle` → `Content.Weathers` | `WeatherChanged`；图标几何绘制 |
| 速度 | `sim.Speed` | `SpeedChanged` |
| 暂停 | `sim.IsPaused` | `PausedChanged` |

## 5. 信息条

- 未选中：显示「点击地块查看」。
- 选中地块：显示坐标、作物名、阶段/成熟、水分状态、预估收获/售价（调用 `Rules`，不自己算）。
- 信息条不占满屏；底部 ActionBar 之上，高度约 160 px。

## 6. 操作按钮

| 按钮 | 调用 | 可用性 |
|---|---|---|
| 播种 | `SimHost.TryPlant(plot, cropId)` | `sim.Validate(new PlantCrop(...))` |
| 浇水 | `SimHost.TryWater(plot)` | `Validate(new WaterPlot(...))` |
| 收获 | `SimHost.TryHarvest(plot)` | `Validate(new HarvestPlot(...))` |
| 卖货 | `SimHost.TrySell(cropId, units)` | `Validate(new SellCrop(...))` |

- 按钮 `Disabled` 状态每 10 tick 或选中变化时重算，不每帧 Validate。
- 按钮只发 `ActionRequested`，由 `Main` 转成 `SimHost` 调用；UI 不直接 `Execute`。
- 卖货数量：本批固定卖 1 单位（后续做数量选择）。

### 6.1 底部三块面板

- 「操作 / 仓库 / 种子」三个 Tab 互斥，只切换可见性，**不调用相机 Fit**，避免开面板时镜头抖动。
- 仓库面板：4 列网格，每格作物图标 + 名称 + `Rules.Inventory.CountUnits` 数量；打开时和每 20 tick 刷新。
- 种子面板：只列 `Plantable` 作物，图标来自 `ui/farming_icons.png`；点击后写回当前种子并切回操作面板。
- 面板高度与操作条接近，展开时不遮挡主要耕地。

## 7. 主题与素材

- 字体：`CuteFantasy-5x9.ttf`（Cute_Fantasy_UI），通过 `Theme.DefaultFont` 设置。
- 面板：`UI_Premade.png` 裁出的九宫格面板（`panel.png`），`NinePatchRect` 使用。
- 按钮：自绘 `StyleBoxFlat`（棕色系）+ 字体；图标取 `Food_Icons_Outline.png` / `UI_Icons.png` 切片。
- 像素风：UI 文本不开抗锯齿以外的特殊处理；图标使用 Nearest。

## 8. 无障碍与可读性

- 金币/日期使用高对比色（深棕底 + 米白字）。
- 按钮禁用时降低不透明度到 0.45，并保留文字。
- 所有玩家可见文案中文；错误码不直接展示给玩家（显示中文映射，调试日志里保留错误码）。
