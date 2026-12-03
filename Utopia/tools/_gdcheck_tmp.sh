#!/usr/bin/env bash
# 临时检查脚本(提交前删除):GDScript 解析检查 + 装饰表现层自测。
set -u
cd "$(dirname "$0")/.."
GODOT="${GODOT_BIN:-godot}"
# 用 git 列出本分支相对 master 改过的 .gd 文件
files=$(git diff --name-only master... | grep '\.gd$' | sed 's|^Utopia/||')
rc=0
while IFS= read -r f; do
    [ -z "$f" ] && continue
    out=$("$GODOT" --headless --check-only --script "res://$f" 2>&1)
    if printf '%s\n' "$out" | grep -Eq "Parse Error|SCRIPT ERROR"; then
        printf '%s\n' "$out"
        echo "^^ $f"
        rc=1
    else
        echo "OK $f"
    fi
done <<< "$files"
echo "--- decor selftest ---"
"$GODOT" --headless --path . --script res://tests/decor_view_selftest.gd 2>&1 | tail -20
echo "gdcheck rc=$rc"
exit "$rc"
