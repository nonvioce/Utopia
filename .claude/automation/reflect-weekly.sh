#!/usr/bin/env bash
# 每周六 20:00 由 cron 调用：让 Claude Code 复盘这一周的会话/决策，合并经验并写 reflections/
# 单实例锁 + 最近 7 天无新笔记则跳过；日志保留 60 天。
set -uo pipefail

REPO="/home/nonvioce/Hermes/file/游戏制作漫漫长路"
VAULT="$REPO/Vault/Claude经验"
AUTO_DIR="$REPO/.claude/automation"
LOG_DIR="$AUTO_DIR/logs"
PROMPT_FILE="$AUTO_DIR/reflect-prompt.md"
LOCK_FILE="$AUTO_DIR/.reflect.lock"
BM="$HOME/.local/basic-memory-venv/bin/basic-memory"
CLAUDE="/opt/data/bin/claude"
STALE_DAYS=7
DRY_RUN=0
[ "${1:-}" = "--dry-run" ] && DRY_RUN=1

export PATH="/opt/data/bin:/opt/data/.local/bin:/usr/local/bin:/usr/bin:/bin:$HOME/.local/basic-memory-venv/bin"
export HF_ENDPOINT="https://hf-mirror.com"
export TZ="Asia/Shanghai"
mkdir -p "$LOG_DIR"
LOG="$LOG_DIR/reflect-$(date +%Y%m%d-%H%M%S).log"

log() { echo "[$(date '+%F %T')] $*" | tee -a "$LOG"; }

# 单实例锁
if ! mkdir "$LOCK_FILE.d" 2>/dev/null; then
  log "另一个反思进程在跑，退出"; exit 0
fi
trap 'rmdir "$LOCK_FILE.d" 2>/dev/null' EXIT

[ -r "$PROMPT_FILE" ] || { log "缺少提示词: $PROMPT_FILE"; exit 2; }
[ -d "$VAULT" ] || { log "缺少 vault: $VAULT"; exit 2; }

# 本周是否有新笔记（sessions/decisions/reflections 任一有 7 天内改动）
NEW=$(find "$VAULT/sessions" "$VAULT/decisions" "$VAULT/reflections" -type f -name '*.md' -mtime -"$STALE_DAYS" 2>/dev/null | wc -l)
TOTAL=$(find "$VAULT" -type f -name '*.md' 2>/dev/null | wc -l)
log "近 ${STALE_DAYS} 天新笔记: $NEW / 总笔记: $TOTAL"
if [ "$NEW" -eq 0 ]; then
  log "近 ${STALE_DAYS} 天无新笔记，跳过本次反思"
  # 连续跳过告警：触发条件依赖「上游有产出」，一旦没人写笔记就会永久空转（真实踩过，2026-11/12 走了三周）
  STALL_FILE="$AUTO_DIR/.reflect-stall-count"
  COUNT=0; [ -r "$STALL_FILE" ] && COUNT=$(cat "$STALL_FILE" 2>/dev/null || echo 0)
  COUNT=$((COUNT + 1)); echo "$COUNT" > "$STALL_FILE"
  if [ "$COUNT" -ge 2 ]; then
    echo "REFLECT_STALLED: 连续 ${COUNT} 次因「近 ${STALE_DAYS} 天无新笔记」跳过——经验库正在空转。请检查：①是否每批收尾都在写 sessions/ 笔记 ②reflect 脚本的 --allowedTools 语法是否仍为 Bash(cmd:*)"
  fi
  exit 0
fi

if [ "$DRY_RUN" = "1" ]; then log "DRY-RUN：将执行 claude 反思，跳过"; exit 0; fi

# 重建索引（新笔记要能被搜索到）
timeout 300 "$BM" project index utopia >>"$LOG" 2>&1 && log "索引已更新" || log "索引更新失败，继续"

log "启动 claude 反思"
timeout 1800 "$CLAUDE" -p "$(cat "$PROMPT_FILE")" \
  --permission-mode default \
  --allowedTools "Read,Write,Edit,Grep,Glob,Bash(git log:*),Bash(git show:*),Bash(ls:*),Bash(cat:*),mcp__basic-memory__*" \
  --max-turns 40 >>"$LOG" 2>&1
RC=$?
log "claude 反思结束 rc=$RC"
echo 0 > "$AUTO_DIR/.reflect-stall-count" 2>/dev/null || true

# 输出新写的反思文件清单
find "$VAULT/reflections" -name '*.md' -newermt '-40 minutes' 2>/dev/null | sed "s|^|REFLECTION_WRITTEN: |" | tee -a "$LOG"

# 日志保留 60 天
find "$LOG_DIR" -name 'reflect-*.log' -mtime +60 -delete 2>/dev/null
exit $RC
