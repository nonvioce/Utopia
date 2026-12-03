# Utopia CI 本地流水线(技术设计 08 §8.5)
# 用法: powershell -ExecutionPolicy Bypass -File tools\ci.ps1
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")

Write-Host "== 1. content-validate"
dotnet run --project tools/ContentValidate/ContentValidate.csproj -v q -- data
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 2. 尺寸门禁(文件/函数只许变小;见 文档/代码质量守则.md)"
python -I tools/check_size.py
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 3/4. build + analyzer(禁 float/Godot/Mech→Domain)"
dotnet build Utopia.sln -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 4b. 警告棘轮(只降不涨;见 文档/代码评审/README.md 档 C)"
python -I tools/check_warnings.py
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 4c. 重复率棘轮(只降不涨;全仓代理指标,见 文档/代码质量守则.md §5)"
python -I tools/check_duplication.py
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 5. unit + coverage(总 ≥70%,Mech ≥90%;确定性夹具含在测试内)"
Remove-Item -Recurse -Force tests/SimCore.Tests/TestResults -ErrorAction SilentlyContinue
# 性能用例在覆盖率插桩下会失真(一万机器 tick 预算 <8ms),单独无插桩跑。
# 给 build server/testhost 留出退出窗口;否则偶发 dotnet test 立即返回 0 且不产出覆盖率。
Start-Sleep -Milliseconds 500
dotnet test tests/SimCore.Tests/SimCore.Tests.csproj -v q --nologo --no-build --filter "Category!=Perf" --settings tests/SimCore.Tests/coverage.runsettings
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$cov = Get-ChildItem tests/SimCore.Tests/TestResults -Recurse -Filter coverage.cobertura.xml |
    Sort-Object LastWriteTime | Select-Object -Last 1
python -I tools/check_coverage.py $cov.FullName 0.70 0.90
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 5b. 性能门禁(无覆盖率插桩;默认不跑,见需求池 E1)"
# 计时用例在满载/冷启动下会假红(墙钟抖动,不是功能回归),因此不再作为全量 CI 的默认门禁。
# 需要时显式开启:$env:UTOPIA_PERF=1; tools\ci.ps1
if ($env:UTOPIA_PERF -eq "1") {
    dotnet test tests/SimCore.Tests/SimCore.Tests.csproj --no-build -v q --nologo --filter "Category=Perf"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} else {
    Write-Host "!! 已跳过性能门禁(默认):计时用例仅显式运行;设置 UTOPIA_PERF=1 启用。"
}

Write-Host "== Game.Tests(SDF/插值/输入映射)"
dotnet test tests/Game.Tests/Game.Tests.csproj -v q --nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6. Godot import + headless 冒烟"
$godot = $env:GODOT_BIN
if (-not $godot) { $godot = "C:\Applications\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe" }
& $godot --headless --path . --import
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& $godot --headless --path . --quit-after 120
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6d. input move selftest (headless script)"
& $godot --headless --path . --script res://tests/input_move_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6e. presentation math selftest (headless script)"
& $godot --headless --path . --script res://tests/presentation_math_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6f. machine tint selftest (headless script)"
& $godot --headless --path . --script res://tests/machine_tint_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6g. machine view tint selftest (headless script)"
& $godot --headless --path . --script res://tests/machine_view_tint_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6h. appearance tint selftest (headless script)"
& $godot --headless --path . --script res://tests/appearance_tint_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6i. inventory toggle selftest (headless script)"
& $godot --headless --path . --script res://tests/inventory_toggle_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6j. shot policy selftest (headless script)"
& $godot --headless --path . --script res://tests/shot_policy_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6k. farm tile selftest (headless script)"
& $godot --headless --path . --script res://tests/farm_tile_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6l. mutation view selftest (headless script)"
& $godot --headless --path . --script res://tests/mutation_view_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6m. mutation tint selftest (headless script)"
& $godot --headless --path . --script res://tests/mutation_tint_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6n. lighting ambient selftest (headless script)"
& $godot --headless --path . --script res://tests/lighting_ambient_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "== 6o. decor view selftest (headless script)"
& $godot --headless --path . --script res://tests/decor_view_selftest.gd
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# Godot's --headless does not render: under headless the shot is never written at
# all (_save_screenshot returns ERR_UNAVAILABLE, so no file exists -- not a black
# image, no file). This step therefore MUST run windowed (no --headless).
# Judgement: exists / non-zero bytes / dimensions >= 100x100 / not all-black / not all-white.
# No pixel comparison -- GPU, driver and window size legitimately differ per machine.
# On a box without a display, skipping requires UTOPIA_SKIP_SHOTS=1 explicitly:
# it is never skipped silently, and the skip prints a loud warning.
# --quit-after counts FRAMES, not wall clock: a stuck window never reaches the
# frame budget, so each run is additionally bounded by a real 120 s timeout below.
# 1800 frames ~ 30s on a healthy machine.
# NOTE: keep this block ASCII-only. Windows PowerShell 5.1 reads this BOM-less
# UTF-8 file with the ANSI codepage, and CJK bytes can swallow a quote or brace.
Write-Host "== 6b. screenshot smoke (windowed; menu/village/nest)"
if ($env:UTOPIA_SKIP_SHOTS -eq "1") {
    Write-Warning "!! SKIPPED the screenshot smoke (UTOPIA_SKIP_SHOTS=1): no frame was verified by this CI run. Display-less machines only."
} else {
    # Per-run directory: concurrent CI runs must not delete each other's frames.
    $shotsDir = Join-Path ([System.IO.Path]::GetTempPath()) ("utopia_shots_" + $PID)
    New-Item -ItemType Directory -Force -Path $shotsDir | Out-Null
    # Wall-clock guard; on expiry kill and fail loudly instead of hanging CI.
    $shotTimeoutMs = 120000
    # Chinese message carried as \u escapes so this file stays ASCII (PS 5.1 + ANSI
    # codepage would otherwise garble/blow up the literal).
    $shotTimeoutMsg = [regex]::Unescape("\u622A\u56FE\u8D85\u65F6\uFF1A\u672C\u673A\u53EF\u80FD\u65E0\u663E\u793A\u8BBE\u5907\uFF0C\u8BBE\u7F6E\u0020\u0055\u0054\u004F\u0050\u0049\u0041\u005F\u0053\u004B\u0049\u0050\u005F\u0053\u0048\u004F\u0054\u0053\u003D\u0031\u0020\u540E\u91CD\u8DD1")
    $shotCases = @(
        @{ Name = "shot_menu.png"; Args = @() },
        @{ Name = "shot_village.png"; Args = @("--village-demo") },
        @{ Name = "shot_nest.png"; Args = @("--spawn-demo") },
        # RC demo: asserts shader compile + GPU link via exit code; also yields a readable lightmap shot.
        @{ Name = "shot_rc_light.png"; Args = @("--rc-demo", "--rc-view=light") }
    )
    $shotPaths = @()
    foreach ($shotCase in $shotCases) {
        $out = Join-Path $shotsDir $shotCase.Name
        Remove-Item -Force $out -ErrorAction SilentlyContinue   # stale image must not pass as this run's result
        $shotArgs = @("--path", ".", "--quit-after", "1800", "--") +
            ($shotCase.Args + @("--shot=" + $out.Replace("\", "/")))
        # Quote args containing spaces (temp dir may live under a "user name" path).
        $shotArgLine = ($shotArgs | ForEach-Object { if ($_ -match "\s") { '"' + $_ + '"' } else { $_ } }) -join " "
        # Use System.Diagnostics.Process, NOT Start-Process -PassThru: the PS 5.1
        # Start-Process object reports ExitCode = $null, and `exit $null` returns 0,
        # which would silently end the loop after the first screenshot.
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $godot
        $psi.Arguments = $shotArgLine
        $psi.UseShellExecute = $false
        $proc = [System.Diagnostics.Process]::Start($psi)
        if (-not $proc.WaitForExit($shotTimeoutMs)) {
            try { $proc.Kill() } catch { }
            $proc.WaitForExit()
            $proc.Dispose()
            Write-Host $shotTimeoutMsg
            exit 1
        }
        $shotExit = $proc.ExitCode
        $proc.Dispose()
        if ($shotExit -ne 0) { exit $shotExit }
        $shotPaths += $out
    }
    python -I tools/check_shot.py @shotPaths
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

Write-Host "CI OK"
