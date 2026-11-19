# Legacy / 归档代码

> 归档时间：2026-10-30（M4 完成后打磨阶段）
> 这些文件**不参与编译、不被运行期引用**，仅保留历史/追溯价值。

| 路径 | 内容 | 归档原因 |
|---|---|---|
| `GameCSharp/` | M0 时期的 C# Godot 表现层（SimViewBridge/WorldView/Hud/InputRouter/…） | 表现层已于 2026-10-24 切换为 GDScript（`src/Game/*.gd`），现行桥只有 `src/Bridge/SimHost.cs` |
| `SimCore/SimContext.cs` | 早期 tick 上下文 `ref struct SimContext` | 未被任何域/机制模块使用；依赖经构造函数显式注入 |
| `tools/freeze_legacy_handles.py` | 一次性冻结旧内容句柄的脚本 | 已执行完毕；再次运行可能重复/错位，禁止作为日常工具 |

## 注意

- Godot 不会编译本目录（`Utopia.csproj`/`SimCore.csproj` 只包含 `src/`）。
- 新增功能不要引用本目录；如需恢复某段旧实现，先评估与当前架构的冲突。
- 现行架构/契约见 `../../文档/游戏架构.md`、`../../文档/实现文档.md`。
