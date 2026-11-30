# Claude 经验库（NAS 本机配置记录）

按 `文档/Claude经验库配置手册.md` §4（Linux）在**本机（UGREEN NAS）**完成配置。
`.claude/` 不进 git（本机配置），换机需按手册重做。

## 已完成（2026-11-26）

| 组件 | 位置 / 状态 |
|---|---|
| basic-memory | `~/.local/basic-memory-venv`（Python 3.14.9，v1.0.0） |
| 项目 utopia | `Vault/Claude经验`，已索引 7 篇（sqlite-vec + bge-small-en-v1.5 384 维） |
| MCP | `claude mcp list` → basic-memory ✔ Connected（local scope，带 `HF_ENDPOINT=https://hf-mirror.com`） |
| 插件 | `basic-memory@basicmachines-co` v1.0.0，project scope ✔ enabled |
| 插件源 | `~/.local/basic-memory-plugin-src/basic-memory-main`（GitHub 不通，走 `gh-proxy.com` + codeload，用 python zipfile 解压——本机**没有 unzip**） |
| hooks | 原件用 `uv run`，本机无 uv → 改成 venv python：`"~/.local/basic-memory-venv/bin/python" -X utf8 "${CLAUDE_PLUGIN_ROOT}/hooks/*.py"`。**两处都要改**：插件缓存 `~/.claude/plugins/cache/basicmachines-co/basic-memory/1.0.0/hooks/hooks.json` 与 marketplace 源 `.../plugins/claude-code/hooks/hooks.json`；插件升级会覆盖，需重打 |
| settings.json | 项目 `.claude/settings.json`：marketplace + enabledPlugins + `basicMemory` 块 + `outputStyle: basic-memory` |
| 共享 skills | `~/.claude/skills/`：memory-reflect / notes / capture / curate / defrag |
| 反思脚本 | `~/scripts/claude_reflect_weekly.sh`（Hermes cron 用）与 `.claude/automation/reflect-weekly.sh`（手动用），同一份内容 |
| 提示词 | `.claude/automation/reflect-prompt.md` |
| 定时 | Hermes cron：周六 20:00 `claude_reflect_weekly.sh`（no_agent，零 Hermes token）；周六 20:35 Hermes 审阅并汇报 |

## 验证过的命令

```bash
BM=~/.local/basic-memory-venv/bin/basic-memory
export HF_ENDPOINT=https://hf-mirror.com
$BM project list                    # utopia → Vault/Claude经验
$BM status --project utopia         # 7 notes / indexed and settled
claude mcp list                     # basic-memory ✔ Connected
claude plugin list                  # basic-memory@basicmachines-co ✔ enabled
bash ~/scripts/claude_reflect_weekly.sh --dry-run   # 近 7 天无新笔记则跳过
claude -p "你开工收到的简报里 Project 名？"          # → utopia（证明 SessionStart hook 生效）
```

## 已知事项

- 本机 Python 只有 3.14（手册写 3.12+），实测可用；pip 走 `-i https://mirrors.aliyun.com/pypi/simple/`。
- HuggingFace 必须 `HF_ENDPOINT=https://hf-mirror.com`，否则索引卡死（症状：`project add` 无输出挂住）。
- `project add` 默认同步索引会阻塞，加 `--no-wait` 再单独 `project index`。
- 反思脚本自带单实例锁、近 7 天无新笔记跳过、日志 60 天清理；日志在 `.claude/automation/logs/`。
- `git clean -fdx` 会删 `Vault/`，**禁止**在本仓库使用。
