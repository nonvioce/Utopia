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

```bash
# Debug：引用 game/dev 假模拟器
python3 -I tools/dotnet9.py build game/Funfun.Game.csproj -c Debug

# Release：不引用 dev 假模拟器
python3 -I tools/dotnet9.py build game/Funfun.Game.csproj -c Release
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
2. 固定步推进 600 tick（不等待真实时间）。
3. 校验地块数 / 地块节点数 / 作物精灵数 / 工人数 / 成熟地块数。
4. **覆盖写** `tools/test-output.txt`，并以退出码表示结果。

### 4.1 截图模式（需显示环境，CI 用）

```bash
# 主界面
python3 -I tools/godot.py --path game -- "--shot=$PWD/artifacts/main.png"

# 选中一块地
python3 -I tools/godot.py --path game -- "--shot=$PWD/artifacts/selected.png" --demo=select

# 成熟作物特写
python3 -I tools/godot.py --path game -- "--shot=$PWD/artifacts/mature.png" --demo=mature
```

`--shot=` 等 30 帧后保存 viewport PNG 并以退出码 0 结束；`--demo=` 只驱动表现层
（选中地块、快进 dev 模拟器、相机聚焦），不重算规则。截图模式必须用 Debug 构建
（依赖 `game/dev` 假模拟器）。本机没有 Xvfb，真实截图由 CI 的 `screenshots` job 产出。

## 5. Debug / Release 行为差异

- **Debug**：`SimulationBootstrap` 使用 `game/dev` 的 `DevSimulationFactory`，
  不需要正式模拟层即可运行与自测。
- **Release**：不引用 `game/dev`（csproj 条件引用 + `#if DEBUG` 分支）。
  正式 `Funfun.Sim` 实现尚未交付，Release 启动会打印：

  `正式模拟层 Funfun.Sim 尚未交付；Release 构建不注入 dev 假数据。`

  随后以退出码 2 结束。这是预期行为，不是构建故障。
- 正式模拟层交付后，只需替换 `SimulationBootstrap.TryCreate` 里的工厂创建，
  表现层其它代码不需要改。

## 6. Android 导出（配置已就绪，本机不导出）

`game/export_presets.cfg` 已配置：

- 包名 `com.nonvioce.funfun`
- minSdk 24 / targetSdk 35
- arm64-v8a
- 导出路径 `build/android/funfun.apk`
- 竖屏由 `project.godot` 的 `display/window/handheld/orientation=1` 保证
- `runnable=false`：只影响编辑器「运行」按钮，不影响
  `godot --export-release "Android" ...`；这样在本机没有 SDK 时
  `--import` 不会触发 Android 运行校验。

本机没有 Android SDK / 导出模板，无法本地产出 APK；APK 留给 CI 构建。

> 环境提示：如果本机全局 Godot EditorSettings 里的
> `export/android/android_sdk_path` 指向不存在的 SDK，`--import` 会打印一行
> `Unable to open Android 'build-tools' directory.`。这是 Android 导出插件对
> 本机环境的探测，不是资源导入错误，命令退出码仍为 0。
