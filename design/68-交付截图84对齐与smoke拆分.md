# 第 68 批 · 交付截图 84 对齐与 Smoke 拆分（优化期收尾 2026-12-19 晚）

> 本批只改文档与 `Main.Smoke.cs` 纯搬运拆分：不改 `docs/**`、`src/Funfun.Sim.Abstractions/**`、
> `交付/` PNG、CI 截图清单、游戏运行时行为。契约零改动；无新增规则计算 / Autoload / 事件总线。

## 1. 改动清单

### 1.1 文档口径对齐（83 → 84 张）

- `README.md`：`check_demo_coverage.py` 口径 `78/83/83` → `79/84/84`；截图说明
  `78 个 --demo + 默认首屏 + 多分辨率 = 83 张` → `79 个 ... = 84 张`；CI
  `screenshots` 段 `83 张（基准 79 + 2 + 2）` → `84 张（基准 80 + 2 + 2）`。
- `game/RUN.md`：三档口径 `基准 79 / 合计 83 / 78 个 case` → `基准 80 / 合计 84 / 79 个 case`；
  截图清单表在 `autumn` 与 `rain` 之间补 `winter` 行（`--demo=winter`，冬季 09:00 默认全景：
  冬淡色调 + 飘雪粒子）；第 4.7 节 demo coverage 实测改为 `demos=79 captures=84 gate=84`；
  文末交付目录 `83 张` → `84 张`，写明为 CI `9546d97`（run 50468263027）产出、md5 与
  CI artifact 逐字节一致。
- `design/最终验收报告.md`：截图张数 / 基准 / `--demo` 数量统一 83→84、79→80、78→79；
  新增 `### 4.1 截图清单更新（2026-12-19 晚）`，记录第 67 批后 84 张与交付目录按 CI
  artifact 同步；同步更新 `Main.Smoke.cs` 行数为 603。
- `design/00-总览与分层.md`：当前架构口径同步为 79 个 `--demo` / 84 张截图 /
  `79 demos / 84 captures / 84 gate`。
- `design/待办.md`：第 69 项「未做」中 README/RUN 与交付目录旧 83 张待同步标为已完成
  （指向第 70 项）；新增第 70 项记录本批与剩余未做；第 16 项同步 Main.Smoke 拆分结果。
- 历史批次记录（`design/66-*`、第 64/65/67/68 项等）中的旧 83 张口径保持原样，未改历史。

### 1.2 `Main.Smoke.cs` 纯搬运拆分

将 `game/scripts/App/Main.Smoke.cs` 中较大的 smoke 段落抽成 `Main.Smoke.Xxx.cs` partial，
`RunSmoke` 内只改为调用 `RunXxxSmoke(...)`；报告键名、报告文本、断言强度与判定逻辑不变。
原 helper 静态方法也原样搬到独立 partial。

| 文件 | 行数 | 内容 |
|---|---:|---|
| `Main.Smoke.cs`（主文件） | 603 | RunSmoke 编排、初段指标/图鉴断言、报告拼装 |
| `Main.Smoke.TerrainVariants.cs` | 49 | 第 54 批草地/道路/耕地过渡变体与遮挡探针 (`RunTerrainVariantSmoke`) |
| `Main.Smoke.WarehouseSell.cs` | 102 | 仓库卖货 / 数量选择器 (`RunWarehouseSellSmoke`) |
| `Main.Smoke.Weather.cs` | 165 | 第 37 批天气/季节详情浮层 (`RunWeatherDetailSmoke`) |
| `Main.Smoke.Interaction.cs` | 138 | 建筑/动物选中、面板与喂食/开工交互 (`RunInteractionSmoke`) |
| `Main.Smoke.SaveRoundTrip.cs` | 127 | 存档往返、坏档拒绝、文件落盘与重绑 (`RunSaveRoundTripSmoke`) |
| `Main.Smoke.Shop.cs` | 127 | 动物商店闭环与失败分支 (`RunShopSmoke`) |
| `Main.Smoke.Requests.cs` | 301 | 委托闭环 (`RunRequestsSmoke`) + 第 19 批单项交付 (`RunRequestSingleDeliverySmoke`) |
| `Main.Smoke.Skills.cs` | 270 | 技能商店购买/刷新/自动刷新/存档 (`RunSkillsSmoke`) |
| `Main.Smoke.AuxDetails.cs` | 438 | 顶栏徽标、各详情浮层、优化期专项等 29 个 try/catch smoke (`RunAuxSmokes`) |
| `Main.Smoke.Helpers.cs` | 272 | 原 `ResolveLogText` / `FindSellableCrop` 等静态辅助方法原样搬移 |

行数前后：`game/scripts/App/Main.Smoke.cs` **2278 → 603 行**（≤800 行门禁）。

## 2. 真实验证输出

以下命令在本机实测（Done 时间 2026-12-19 晚）：

```text
$ python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Debug
Build succeeded.
    0 Warning(s)
    0 Error(s)

$ python3 -I tools/dotnet9.py build game/Funfun.Game.sln -c Release -warnaserror
Build succeeded.
    0 Warning(s)
    0 Error(s)

$ python3 -I tools/godot.py --headless --path game -- --smoke
result=PASS
（tools/test-output.txt md5=6c8ed84bb15ce79ce7a2fcc977b60f7b，674 行，与拆分前逐字节一致）

$ python3 -I tools/check_demo_coverage.py
demo coverage: PASS demos=79 captures=84 gate=84

$ python3 precheck（bash /opt/data/scripts/precheck.sh）
PRECHECK rc=0 用时=22s

$ git diff --stat docs/ src/Funfun.Sim.Abstractions
（空输出）

$ wc -l game/scripts/App/Main.Smoke.cs
603 game/scripts/App/Main.Smoke.cs
```

- 报告键名与文本自查：拆分前 `tools/test-output.txt` 备份 md5 为
  `6c8ed84bb15ce79ce7a2fcc977b60f7b`；拆分后 `--smoke` 重写同一文件，md5 不变，674 行
  逐字节一致（`warehouseSell` / `quantity` / `weather` / `weatherData` / `buildingPick` /
  `animalPick` / `plotSwitch` / `saveRoundTrip` / `saveDetail` / `shop` / `shopFail` /
  `request` / `requestFail` / `requestOne` / `skills` / `skillsFail` / `skillsRefresh` /
  `skillsAuto` / `terrainMix` / `occlusion` 及全部 aux smoke 行均保留原键名与原文本）。
- 契约目录：`git diff docs/ src/Funfun.Sim.Abstractions` 为空。
- 边界：未改 `交付/` 下任何 PNG、未改 `.github/` 截图清单；本机未运行 `--shot` 重渲染。

## 3. 未做与边界

- 本机无 Xvfb / libGL，未重渲染 84 张截图；沿用 CI run 50468263027（`9546d97`）artifact，
  已由 Hermes 解包到 `交付/表现层截图/` 并与 artifact 逐字节 md5 对齐。
- 未新增/删除 `--demo` 或 CI `capture` 列表；历史批次文档中的旧 83 张口径按约定保留。
- 未运行 `godot --shot` 全量截图；未伪造 PNG。
- 早期 `design/01–04` 仍未逐篇重写（见 `design/待办.md` 第 16/67 项）。
