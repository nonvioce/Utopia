# Claude 经验库配置手册

> 适用仓库：`游戏制作漫漫长路`。目标：Claude Code 自动把经验沉淀到 Obsidian vault，并每周六 20:00 自动反思一次。

## 1. 架构

```text
Claude Code
  ├─ 插件 basic-memory@basicmachines-co
  │    ├─ SessionStart hook → 注入知识库简报
  │    └─ PreCompact hook   → 写会话检查点
  ├─ MCP basic-memory       → bm_* 工具（读写/搜索 vault）
  └─ 每周六 20:00 定时任务
       └─ claude -p "memory-reflect" → 合并经验 + 写 reflections/
                │
                ▼
Vault/Claude经验/（Obsidian 打开 Vault/）
  ├─ 索引.md
  ├─ sessions/      会话检查点
  ├─ reflections/   定期反思
  ├─ decisions/     决策记录
  └─ <主题>.md      长期方法页
```

## 2. 路径对照

| 项 | Windows | Linux（示例） |
|---|---|---|
| 仓库 | `C:\Users\Administrator\Desktop\游戏制作漫漫长路` | `~/游戏制作漫漫长路` |
| vault | `<仓库>\Vault` | `<仓库>/Vault` |
| Basic Memory 项目 | `utopia` → `<仓库>\Vault\Claude经验` | `utopia` → `<仓库>/Vault/Claude经验` |
| venv | `C:\Users\Administrator\.local\basic-memory-venv` | `~/.local/basic-memory-venv` |
| 插件本地源 | `C:\Users\Administrator\.local\basic-memory-plugin-src\basic-memory-main` | `~/.local/basic-memory-plugin-src/basic-memory-main` |
| 定时脚本 | `.claude/automation/reflect-weekly.sh` | 同左 |
| 定时任务 | Windows 任务计划 `ClaudeMemoryReflect` | cron |

## 3. Windows 配置

### 3.1 安装 basic-memory

```bash
python -m venv "$HOME/.local/basic-memory-venv"
"$HOME/.local/basic-memory-venv/Scripts/python.exe" -m pip install -U pip basic-memory
```

### 3.2 注册项目

```bash
BM="$HOME/.local/basic-memory-venv/Scripts/basic-memory.exe"
"$BM" project add utopia 'C:\Users\Administrator\Desktop\游戏制作漫漫长路\Vault\Claude经验' --local
"$BM" project default utopia
```

如果向量模型下载失败（HuggingFace 超时）：

```bash
HF_ENDPOINT=https://hf-mirror.com "$BM" project index utopia
```

### 3.3 注册 MCP

```bash
cd "C:/Users/Administrator/Desktop/游戏制作漫漫长路"
claude mcp add -s local basic-memory \
  -e HF_ENDPOINT=https://hf-mirror.com \
  -- "C:/Users/Administrator/.local/basic-memory-venv/Scripts/basic-memory.exe" mcp --project utopia
```

### 3.4 安装 Claude Code 插件

GitHub 直连被重置时，用 codeload 下载 + 本地 marketplace：

```bash
curl -L -o /tmp/bm.zip https://codeload.github.com/basicmachines-co/basic-memory/zip/refs/heads/main
unzip -q /tmp/bm.zip -d "$HOME/.local/basic-memory-plugin-src"
"$BM" install claude-code \
  --source 'C:\Users\Administrator\.local\basic-memory-plugin-src\basic-memory-main' \
  --scope project --yes
```

GitHub 可用时也可以直接：

```bash
"$BM" install claude-code --scope project --yes
```

### 3.5 hooks 补丁（没有 uv 时）

插件原版 hooks 用 `uv run --quiet --script`。没有 uv 时，改成 venv Python + UTF-8：

- 文件：插件缓存 `<...>\.claude\plugins\cache\basicmachines-co\basic-memory\1.0.0\hooks\hooks.json`，以及本地 marketplace 源里的同名文件。
- `session_start.py` 的 command 改为：

```json
"\"C:/Users/Administrator/.local/basic-memory-venv/Scripts/python.exe\" -X utf8 \"${CLAUDE_PLUGIN_ROOT}/hooks/session_start.py\""
```

- `pre_compact.py` 同理。
- 如果安装了 uv，可以不改，原版即可。

### 3.6 settings.json

项目 `.claude/settings.json`（已 gitignore，不跨机同步）：

```json
{
  "extraKnownMarketplaces": {
    "basicmachines-co": {
      "source": {
        "source": "directory",
        "path": "C:\\Users\\Administrator\\.local\\basic-memory-plugin-src\\basic-memory-main"
      }
    }
  },
  "enabledPlugins": {
    "basic-memory@basicmachines-co": true
  },
  "basicMemory": {
    "primaryProject": "utopia",
    "secondaryProjects": [],
    "captureFolder": "sessions",
    "rememberFolder": "bm-remember",
    "recallTimeframe": "3d",
    "preCompactCapture": "extractive",
    "sessionProfile": "general",
    "captureEvents": true,
    "placementConventions": "- sessions/ 存放会话检查点\n- reflections/ 存放定期反思\n- decisions/ 存放决策笔记\n- 其余主题按内容平铺，不建空目录。",
    "teamProjects": {}
  },
  "outputStyle": "basic-memory"
}
```

注意：Claude Code 的 Edit 工具会拒绝顶层 `basicMemory` 字段，但运行时能正常加载。以后改它用插件 `/basic-memory:bm-setup` 或脚本写入，不要用 Edit 工具。

### 3.7 安装共享 skills

```bash
# 官方方式（需要 npx + GitHub）
npx skills add basicmachines-co/basic-memory/skills -g

# 离线方式：从解压后的仓库复制
mkdir -p "$HOME/.claude/skills"
cp -r "$HOME/.local/basic-memory-plugin-src/basic-memory-main/skills/"memory-{reflect,notes,capture,curate,defrag} "$HOME/.claude/skills/"
```

### 3.8 定时任务（每周六 20:00）

相关文件：

- `.claude/automation/reflect-weekly.sh` — 执行脚本
- `.claude/automation/reflect-prompt.md` — 反思提示词
- `.claude/automation/register-task.ps1` — 注册任务

在**管理员 PowerShell**中注册：

```powershell
& "C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -ExecutionPolicy Bypass -File "C:\Users\Administrator\Desktop\游戏制作漫漫长路\.claude\automation\register-task.ps1"
```

如果提示找不到 `powershell`，用上面的完整路径；窗口必须是管理员。

验证：

```powershell
Get-ScheduledTask -TaskName ClaudeMemoryReflect | Format-List TaskName, State
(Get-ScheduledTask -TaskName ClaudeMemoryReflect).Actions |
    Format-List Execute, Arguments, WorkingDirectory
Get-ScheduledTaskInfo -TaskName ClaudeMemoryReflect |
    Format-List NextRunTime, LastRunTime, LastTaskResult
```

预期：`Execute = C:\Program Files\Git\usr\bin\bash.exe`，`NextRunTime` 为周六 20:00。

手动跑一次：

```powershell
Start-ScheduledTask -TaskName ClaudeMemoryReflect
```

日志：`.claude/automation/logs/reflect-*.log`。

说明：
- 任务只在当前用户登录时运行；`StartWhenAvailable` 会在错过时间后补跑。
- 脚本自带单实例锁和“最近 7 天无新笔记则跳过”。
- 需要真正“未登录也运行”时，请在任务计划程序里为任务保存用户凭据，或改用服务器。

## 4. Linux 配置

### 4.1 前置

- git、Python 3.12+、Claude Code CLI
- 可选：Node/npx（安装共享 skills 用）
- NAS 已同步仓库，或直接 git clone
- 确认 `Vault/Claude经验` 存在

### 4.2 venv + basic-memory

```bash
python3.12 -m venv ~/.local/basic-memory-venv
~/.local/basic-memory-venv/bin/pip install -U pip basic-memory
BM=~/.local/basic-memory-venv/bin/basic-memory
$BM --version
```

### 4.3 注册项目

```bash
REPO="$HOME/游戏制作漫漫长路"   # 按实际同步路径修改
$BM project add utopia "$REPO/Vault/Claude经验" --local
$BM project default utopia
HF_ENDPOINT=https://hf-mirror.com $BM project index utopia   # HuggingFace 不通时
```

### 4.4 注册 MCP

```bash
cd "$REPO"
claude mcp add -s local basic-memory \
  -e HF_ENDPOINT=https://hf-mirror.com \
  -- "$HOME/.local/basic-memory-venv/bin/basic-memory" mcp --project utopia
claude mcp list
```

### 4.5 安装插件

GitHub 可用：

```bash
$BM install claude-code --scope project --yes
```

GitHub 不通：按 3.4 用 codeload 下载，再：

```bash
$BM install claude-code --source "$HOME/.local/basic-memory-plugin-src/basic-memory-main" --scope project --yes
```

### 4.6 hooks

推荐安装 uv，原版 hooks 直接工作：

```bash
curl -LsSf https://astral.sh/uv/install.sh | sh
```

或者按 3.5 的方式改成 venv Python：

```json
"\"$HOME/.local/basic-memory-venv/bin/python\" -X utf8 \"${CLAUDE_PLUGIN_ROOT}/hooks/session_start.py\""
```

注意：JSON 里不能直接写 `$HOME`，请展开成绝对路径，例如 `/home/alice/.local/basic-memory-venv/bin/python`。

### 4.7 settings.json

同 3.6，路径按 Linux 修改。`primaryProject` 仍是 `utopia`。该文件已 gitignore，需要在 Linux 重新写一次。

### 4.8 共享 skills

```bash
npx skills add basicmachines-co/basic-memory/skills -g

# 或从本地解压目录复制
mkdir -p ~/.claude/skills
cp -r "$HOME/.local/basic-memory-plugin-src/basic-memory-main/skills/"memory-{reflect,notes,capture,curate,defrag} ~/.claude/skills/
```

### 4.9 cron（每周六 20:00）

```bash
chmod +x "$REPO/.claude/automation/reflect-weekly.sh"
crontab -e
```

加入：

```cron
0 20 * * 6 /home/<user>/游戏制作漫漫长路/.claude/automation/reflect-weekly.sh >> /home/<user>/游戏制作漫漫长路/.claude/automation/logs/cron.log 2>&1
```

`0 20 * * 6` = 周六 20:00。cron 的 PATH 很干净，脚本已补常见路径；如果 `claude` 仍找不到，在 crontab 顶部加：

```cron
PATH=/usr/local/bin:/usr/bin:/bin:/home/<user>/.local/bin
```

验证：

```bash
bash "$REPO/.claude/automation/reflect-weekly.sh" --dry-run
tail -n 50 "$REPO"/.claude/automation/logs/reflect-*.log
```

## 5. 日常使用

- 会话开始：自动注入 Basic Memory 简报。
- 上下文压缩前：自动写会话检查点到 `sessions/`。
- `/basic-memory:bm-checkpoint`：手动写完整交接。
- `/basic-memory:bm-decide`：记录决策。
- `/basic-memory:bm-remember <文本>`：快速记一条。
- `/memory-reflect`：手动触发反思。
- 每周六 20:00：自动反思并写 `reflections/`。

## 6. 验证清单

```bash
claude mcp list                 # basic-memory ✔ Connected
bm project list                 # utopia 为默认
bm status --project utopia      # indexed_entities > 0
bm hook status --harness claude --project-dir <仓库路径>
                                # primary project: utopia
claude plugin list              # basic-memory enabled
```

Windows 任务：

```powershell
Get-ScheduledTaskInfo -TaskName ClaudeMemoryReflect
```

## 7. 常见问题

| 现象 | 原因 / 处理 |
|---|---|
| 向量模型下载失败 | `HF_ENDPOINT=https://hf-mirror.com` 后重新 `project index` |
| hook 输出中文乱码 | hooks.json 的 Python 命令加 `-X utf8` |
| 任务返回 127 | 用了 `C:\Windows\System32\bash.exe`（WSL）；改为 Git Bash 的 `C:\Program Files\Git\usr\bin\bash.exe` |
| `Register-ScheduledTask` 拒绝访问 | 需要管理员 PowerShell；用 UAC 提权运行 `register-task.ps1` |
| `basicMemory` 被 Edit 工具拒绝 | 运行时能加载；用插件 setup 或脚本写，不要用 Edit 工具 |
| 插件升级后 hooks 失效 | 升级会覆盖 hooks.json 的 Python 补丁，重新打 |
| `git clean -fdx` | 会删除 ignored 的 `Vault/`，禁止在此仓库使用 |
| `.claude` 不同步 | `.stignore` 的 `(?d).*` 忽略点开头目录；每台机器单独配置 |
| Vault 不同步 | `Vault/` 不以点开头，NAS 会同步；确认两台机器路径 |
| 定时任务没跑 | 任务只在用户登录时运行；检查 `LastTaskResult` 和日志 |

## 8. 安全与维护

- vault 里不写密钥、token、账号、内网地址。
- 定时任务使用 `--permission-mode default` + 工具白名单（Read/Write/Edit/Grep/Glob + `mcp__basic-memory`），不要改成 bypass。
- 日志保留 60 天，自动清理；`.claude/automation/logs/` 已 gitignore。
- 插件本地 marketplace 路径是本机路径，换机需重新安装。
- 修改 `reflect-prompt.md` 即可调整反思规则；修改 `reflect-weekly.sh` 的 find 条件可调整“多久没变化就跳过”。
