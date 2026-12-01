---
title: 构建与CI
type: note
permalink: utopia/构建与ci
tags:
- ci
- build
- method
---

# 构建与 CI

适用：改大文件、加新测试、动 CI 工作流、Godot 资源导入。

## 规则

1. **加功能前先看行数**。尺寸门禁：新 `.cs` ≤800 行、`.gd` ≤500 行、单函数 ≤80；存量超标只许变小。
   - 实例：B3a 加调度刻前先拆 `SimEngine.Schedule.cs`（`521cf66`）；S2 拆 `ItemCore.OnTransferRequest`（`b1a56ef`）。
2. **Godot 相关改动先 `--import`**。新增 `.gd` 的 `class_name` 或资源变更不导入，C# 侧解析不到全局类。
3. **CI 要能冷启动**。GodotSharp nupkgs 已入库（`third_party` 相对路径，`31c9146`），构建不再依赖在线还原。
4. **godot headless job 仍缺**。冷缓存下 mono 程序集布局与全局类缓存初始化未通，job 已撤（`485158c`），转 B7 跟踪；当前 GDScript 自测只在本地 `tools/ci.sh` 跑。
5. **测试提速不等于减断言**。用配置/调试注入构造初态；全量约 8 分钟，Claude 只跑定向，全量交 PM。

## 识别点

- 报「类型或命名空间不存在」但代码明明有 → 先查 `--import`/程序集布局，不要改代码。
- 本地绿、CI 红 → 先看是否依赖了未入库的构建产物或在线包源。
- 用例只在满负载红 → 按计时型处理，不要改阈值。

## 相关

- [[sessions/2026-11-23-B4-机器族与通电可视化]]
- [[测试与可证伪性]]
- [[decisions/2026-12-01-测试提速用参数注入]]
