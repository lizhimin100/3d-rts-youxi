#Requires -Version 5.1
<#
  职责：游戏仓库唯一的"跑一下"入口（开发/体检/推演/截图都走这里）
  用法（在仓库根目录或任意目录）：
    ./Tools/run-game.ps1                          # 正常启动（有窗口）
    ./Tools/run-game.ps1 --check                  # 无窗口体检（失败退出码非 0）
    ./Tools/run-game.ps1 --simulate --games=5     # 只用 Model 跑 5 局，输出数值报告
    ./Tools/run-game.ps1 --shot battle_plan       # 离屏截图（默认落 .artifacts/shots/<画面>.png）
    ./Tools/run-game.ps1 --shot hud out.png       # 指定输出路径
    ./Tools/run-game.ps1 --help

  找 Godot 的顺序：环境变量 GODOT_BIN → 本机已知路径 → PATH 里的 godot。
  想固定用某个版本：$env:GODOT_BIN = 'D:\Godot\godot.exe'
#>
[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $Rest = @()
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot

# PS 5.1 的 Start-Process 会把当前环境变量逐个塞进大小写不敏感的字典：从 Git Bash / MSYS
# 启动时若同时存在 Path/PATH（或 http_proxy/HTTP_PROXY 这类大小写重复键），就会报
# "已添加项。字典中的关键字…" 导致子进程根本起不来。
# 只在当前进程内存里去重：不改注册表/用户环境、不清空其它变量、不打印变量值（B01）。
function Repair-DuplicateProcessEnv {
    $vars = [Environment]::GetEnvironmentVariables()
    $groups = @{}
    foreach ($k in @($vars.Keys)) {
        $name = [string]$k
        $upper = $name.ToUpperInvariant()
        if (-not $groups.ContainsKey($upper)) { $groups[$upper] = @() }
        $groups[$upper] += $name
    }
    $fixed = 0
    foreach ($upper in @($groups.Keys)) {
        $names = @($groups[$upper])
        if ($names.Count -le 1) { continue }
        $values = @()
        foreach ($n in $names) {
            $v = [Environment]::GetEnvironmentVariable($n)
            if (-not [string]::IsNullOrEmpty($v)) { $values += $v }
        }
        $merged = ""
        if ($upper -eq "PATH") {
            # PATH 合并全部同名变体的片段并按原顺序去重，保留 dotnet / Godot 等查找能力
            $parts = New-Object System.Collections.Generic.List[string]
            $seen = @{}
            foreach ($v in $values) {
                foreach ($seg in ([string]$v).Split(';')) {
                    $t = $seg.Trim()
                    if ($t.Length -eq 0) { continue }
                    $key = $t.ToLowerInvariant()
                    if (-not $seen.ContainsKey($key)) {
                        $seen[$key] = $true
                        $parts.Add($t)
                    }
                }
            }
            $merged = ($parts -join ';')
        } else {
            foreach ($v in $values) { if ($v.Length -gt 0) { $merged = $v } }
        }
        foreach ($n in $names) { [Environment]::SetEnvironmentVariable($n, $null) }
        $canon = if ($upper -eq "PATH") { "Path" } else { $names[0] }
        [Environment]::SetEnvironmentVariable($canon, $merged)
        $fixed += 1
    }
    if ($fixed -gt 0) {
        Write-Host "[run-game] 环境变量大小写去重：$fixed 组（仅当前进程）"
    }
}
Repair-DuplicateProcessEnv

function Show-Usage {
    @"
用法：
  Tools/run-game.ps1                         正常启动（短局：规划/执行 + CP）
  Tools/run-game.ps1 --short                 显式短局（截图/QA 用；正常启动已是短局）
  Tools/run-game.ps1 --check                 无窗口体检（数据/文案/资源/分层/存档隔离/文档）
  Tools/run-game.ps1 --simulate [--games=N]  100 局：胜率 / 回合数 / 卡手率 / 运动学（报告写 .artifacts/sim/）
  Tools/run-game.ps1 --playtest --profile=<name|all> --encounters=W01,W02 --games=20 --seed=1
                                             有限理性诊断（报告写 .artifacts/07a/；纯 Model，不写正式数据）
  Tools/run-game.ps1 --squad                 试玩真小队（框选 / 移动 / 集火 / 驻守）
  Tools/run-game.ps1 --battle --level=<id>   直接单场调试（不经过长局路线图）
  Tools/run-game.ps1 --shot <画面> <输出.png> 离屏截图（hud 画面会真点一次「建造」）
  Tools/run-game.ps1 --shot theme out.png --shot-res=1920x1080  指定分辨率截图（默认 1920x1080）
  Tools/run-game.ps1 --import                重新扫描资源（加了新类名/新场景后跑一次）
  Tools/run-game.ps1 --round-test            半回合制自检（规划/执行/CP/小队/部署，无窗口）
  Tools/run-game.ps1 --help                  这张表

画面列表：Content/data/screens.json
Godot 路径：环境变量 GODOT_BIN，或本机已知安装路径，或 PATH 里的 godot。
"@ | Write-Host
}

function Find-Godot {
    if ($env:GODOT_BIN) {
        if (Test-Path $env:GODOT_BIN) { return $env:GODOT_BIN }
        throw "GODOT_BIN 指向的文件不存在：$env:GODOT_BIN"
    }
    $candidates = @(
        "E:/编辑器/tools/godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe",
        "E:/Program Files (x86)/Steam/steamapps/common/Godot Engine/godot.windows.opt.tools.64.exe"
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) { return $c }
    }
    $cmd = Get-Command godot -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "找不到 Godot。请设置 GODOT_BIN，或把 godot 放进 PATH。"
}

$Godot = Find-Godot

# PS 5.1 在 Stop 模式下会把原生程序的 stderr 当成终止错误（Godot 一启动就有一条无害的
# 证书告警）。包一层：调用期间切到 Continue，退出码仍然按进程对象判定。
#
# 2026-12-06 BATON_11：**stdout 挂起修复**。
# 旧实现用 `& $Godot @args` 把子进程输出直接接到 PowerShell 管道：当调用方（CI / 沙箱
# 采集器）同时截获 stdout+stderr 时，PS 5.1 的同步读取会在管道缓冲区写满后死锁。
# 现在改为 OS 级重定向到 `.artifacts/logs/*.out.log`，进程结束后再一次性打印；
# 文件句柄由内核直接写，不存在"读得慢 → 管道满 → Godot 卡住"的链路。
function Invoke-Godot {
    param([string[]] $GodotArgs = @())
    $prev = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    $logDir = Join-Path $Root ".artifacts/logs"
    if (-not (Test-Path $logDir)) {
        New-Item -ItemType Directory -Force -Path $logDir | Out-Null
    }
    $stamp = Get-Date -Format "yyyyMMdd_HHmmss_fff"
    $tag = [guid]::NewGuid().ToString("N").Substring(0, 6)
    $outFile = Join-Path $logDir ("godot_" + $stamp + "_" + $tag + ".out.log")
    $errFile = Join-Path $logDir ("godot_" + $stamp + "_" + $tag + ".err.log")
    # 参数里可能含空格 / 引号：逐个按 Windows 命令行规则包一层。
    $parts = @()
    foreach ($a in $GodotArgs) {
        $s = [string]$a
        if ($s -match '[\s"]') {
            $parts += ('"' + ($s -replace '"', '\"') + '"')
        } else {
            $parts += $s
        }
    }
    $argLine = ($parts -join ' ')
    Write-Host "[run-game] spawn: $Godot $argLine"
    try {
        $proc = Start-Process -FilePath $Godot -ArgumentList $argLine `
            -WorkingDirectory $Root -NoNewWindow -Wait -PassThru `
            -RedirectStandardOutput $outFile -RedirectStandardError $errFile
        # 进程结束后再读日志：写端可能还有一秒半秒没释放（mono 包装器 / 杀进程时），
        # 用 FileShare.ReadWrite 打开，绝不因为"文件被占用"把 TRUE 的检查结果读成失败。
        if (Test-Path $outFile) {
            $text = Read-SharedText $outFile
            if ($text.Length -gt 0) { [Console]::Out.Write($text) }
        }
        if (Test-Path $errFile) {
            $errText = Read-SharedText $errFile
            if ($errText.Length -gt 0) { [Console]::Error.Write($errText) }
        }
        # PS 5.1：Start-Process -Wait -PassThru 才会把真实退出码写进对象；
        # 手工 WaitForExit() 在本机组合下会留下 $null（曾把失败误报成 0）。
        if ($null -eq $proc.ExitCode) { return 1 }
        return [int]$proc.ExitCode
    }
    catch {
        Write-Host "[run-game] 启动 Godot 失败：$_" -ForegroundColor Red
        return 1
    }
    finally {
        $ErrorActionPreference = $prev
    }
}

# 共享只读打开日志：即使 Godot / mono 包装器还攥着写句柄，也不会抛"文件正由另一进程使用"。
function Read-SharedText {
    param([string] $Path)
    try {
        $fs = [IO.File]::Open($Path, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
        try {
            $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::UTF8)
            return $sr.ReadToEnd()
        }
        finally {
            $fs.Dispose()
        }
    }
    catch {
        return ""
    }
}

$mode = "run"
$pass = @()
$shotName = $null
$shotOut = $null
## 截图分辨率（正式默认 1920x1080；其他显式尺寸仍可用 --shot-res=1600x720 兼容）
$shotRes = "1920x1080"
## 短局/长局开关：必须放在 `--` 之后，OS.get_cmdline_user_args() 才收得到。
$userMode = ""
## 其它游戏参数（--map= / --speed= / --no-adjutant …）：同样必须放在 `--` 之后。
$gameArgs = @()

for ($i = 0; $i -lt $Rest.Count; $i++) {
    $a = $Rest[$i]
    # --shot-res 要在 switch 之前截住：switch 是精确匹配，带 = 的参数会掉进 default。
    if ($a -like "--shot-res=*") {
        $shotRes = $a.Substring("--shot-res=".Length)
        if ($shotRes -notmatch '^\d{3,4}x\d{3,4}$') { throw "--shot-res 格式应为 宽x高，例如 1600x720" }
        continue
    }
    # `--simulate 20` 这种裸数字 = 20 局（验收命令就写这个口径）。
    if ($mode -eq "simulate" -and $a -match '^\d+$') {
        $pass += "--games=$a"
        continue
    }
    # -Wildcard 必须显式开：PowerShell 的 switch 默认只做 -eq，
    # 带 `*` 的模式（--map= / --speed= / --phase-seconds=）会静默掉进 default，
    # 被当成引擎参数塞到 `--` 前面，游戏侧 OS.get_cmdline_user_args() 就永远收不到。
    switch -Wildcard ($a) {
        "--help"     { Show-Usage; exit 0 }
        "--check"    { $mode = "check"; continue }
        "--simulate" { $mode = "simulate"; continue }
        "--playtest" { $mode = "playtest"; continue }
        "--import"   { $mode = "import"; continue }
        "--round-test" { $mode = "round"; continue }
        "--squad"    { $mode = "squad"; continue }
        "--battle"   { $mode = "battle"; continue }
        "--level=*"  { $gameArgs += $a; continue }
        "--run-seed=*" { $gameArgs += $a; continue }
        "--short"    { $userMode = "--short"; continue }
        # 常见游戏参数：不能当引擎参数传，否则 Game 侧的 OS.get_cmdline_user_args() 收不到。
        "--map=*"     { $gameArgs += $a; continue }
        "--no-map"    { $gameArgs += $a; continue }
        "--no-adjutant" { $gameArgs += $a; continue }
        "--speed=*"   { $gameArgs += $a; continue }
        "--select-id=*" { $gameArgs += $a; continue }
        "--kill-log"  { $gameArgs += $a; continue }
        "--legacy-move" { $gameArgs += $a; continue }
        # 截图/自检用：把单场时长压短（正式局恒为 60 秒，只有测试才传）。
        "--phase-seconds=*" { $gameArgs += $a; continue }
        "--shot" {
            if ($i + 1 -ge $Rest.Count) { throw "--shot 需要至少一个参数：<画面> [输出.png]" }
            $mode = "shot"
            $shotName = $Rest[$i + 1]
            # 输出路径可省：默认收口到 .artifacts/shots/<画面>.png（仓库根目录不再落散图）
            if ($i + 2 -lt $Rest.Count -and $Rest[$i + 2] -notlike "--*") {
                $shotOut = $Rest[$i + 2]
                $i += 2
            } else {
                $shotOut = ""
                $i += 1
            }
            continue
        }
        default { $pass += $a }
    }
}

# 新克隆/刚加资源：没有 .godot 就先扫一遍，否则类名与导入资源都是旧的
$cache = Join-Path $Root ".godot/global_script_class_cache.cfg"
if (-not (Test-Path $cache)) {
    Write-Host "[run-game] 首次运行，扫描资源（--import）..."
    $null = Invoke-Godot -GodotArgs @("--headless", "--path", $Root, "--import")
}

Write-Host "[run-game] Godot: $Godot"

# --- C# 内核构建（Model/ 纯 C#，Godot 只是宿主）------------------------------
# 每次入口前先编一次：`--check` 里有一条"C# 内核已编译"的断言，
# 手工 dotnet build 忘记跑就会红；这里替你跑掉（增量构建通常 1~2 秒）。
function Build-CSharp {
    $proj = Join-Path $Root "战争原岛.csproj"
    if (-not (Test-Path $proj)) { return }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw "找不到 dotnet（C# 内核需要 .NET 8 SDK）。装好后重试，或删掉 战争原岛.csproj 走纯 GDScript。"
    }
    & dotnet build $proj -v q --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) {
        Write-Host "[run-game] C# 构建失败（退出码 $LASTEXITCODE）" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}
Build-CSharp

switch ($mode) {
    "import" {
        exit (Invoke-Godot -GodotArgs @("--headless", "--path", $Root, "--import"))
    }
    "check" {
        $code = Invoke-Godot -GodotArgs @("--headless", "--path", $Root, "--script", "Tests/checks/check_all.gd")
        if ($code -ne 0) { Write-Host "[run-game] 体检失败（退出码 $code）" -ForegroundColor Red }
        exit $code
    }
    "round" {
        exit (Invoke-Godot -GodotArgs @("--headless", "--path", $Root, "--", "--round-test"))
    }
    "squad" {
        $squadArgs = @("--path", $Root, "res://Screens/scenes/战役.tscn") + $pass
        exit (Invoke-Godot -GodotArgs $squadArgs)
    }
    "battle" {
        # 长局之外的直接单场调试入口：--battle --level=level_t1_04_gnoll_chieftain
        $battleArgs = @("--path", $Root, "res://Screens/scenes/战役.tscn")
        if ($gameArgs.Count -gt 0) {
            $battleArgs += @("--") + $gameArgs
        }
        exit (Invoke-Godot -GodotArgs $battleArgs)
    }
    "simulate" {
        # 兼容 `--simulate 20` 这种裸数字写法（等价 --games=20）。
        $norm = @()
        foreach ($a in $pass) {
            if ($a -match '^\d+$') { $norm += ("--games=" + $a) } else { $norm += $a }
        }
        $pass = $norm
        # 临时报告统一收口到 .artifacts/sim/（--out 由这里补，用户自带就不覆盖）
        $simOut = ""
        if (-not ($pass | Where-Object { $_ -like '--out=*' })) {
            $simDir = Join-Path $Root ".artifacts/sim"
            if (-not (Test-Path $simDir)) { New-Item -ItemType Directory -Force -Path $simDir | Out-Null }
            $simOut = "--out=res://.artifacts/sim/sim_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".json"
        }
        $simArgs = @("--headless", "--path", $Root, "--script", "Tests/sim/run_simulate.gd", "--") + $pass
        if ($simOut -ne "") { $simArgs += $simOut }
        exit (Invoke-Godot -GodotArgs $simArgs)
    }
    "playtest" {
        $ptArgs = @("--headless", "--path", $Root, "--script", "Tests/sim/run_playtest.gd", "--") + $pass
        exit (Invoke-Godot -GodotArgs $ptArgs)
    }
    "shot" {
        if ([string]::IsNullOrEmpty($shotOut)) {
            $shotOut = Join-Path $Root ".artifacts/shots/$shotName.png"
        }
        $abs = if ([IO.Path]::IsPathRooted($shotOut)) { $shotOut } else { Join-Path (Get-Location).Path $shotOut }
        $abs = [IO.Path]::GetFullPath($abs)
        $dir = Split-Path -Parent $abs
        if ($dir -and -not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        if (Test-Path $abs) { Remove-Item -Force $abs }
        # `--shot` 默认走 App.test_mode（= 长局，好让旧自检稳定）；
        # 规划阶段只在短局存在，所以 planning* 画面必须显式带 --short。
        $shotMode = @()
        if ($shotName -like "planning*") { $shotMode = @("--short") }
        $shotArgs = @("--path", $Root, "--resolution", $shotRes, "--audio-driver", "Dummy",
            "res://Tests/checks/shot_runner.tscn", "--") + $shotMode + $gameArgs + @(
            "--screen=$shotName", "--shot-out=$abs", "--shot-size=$shotRes", "--offscreen")
        $code = Invoke-Godot -GodotArgs $shotArgs
        if ($code -eq 0 -and (Test-Path $abs)) {
            Write-Host "[run-game] 截图：$abs"
        } else {
            Write-Host "[run-game] 截图失败（退出码 $code）" -ForegroundColor Red
        }
        exit $code
    }
    default {
        # 有 --short/--long 时，把开关和剩余参数都放到 `--` 之后；
        # 没有开关时保持原样（正常启动由 Game 默认走短局）。
        if ($userMode -ne "" -or $gameArgs.Count -gt 0) {
            exit (Invoke-Godot -GodotArgs (@("--path", $Root) + $pass + @("--", $userMode) + $gameArgs))
        }
        exit (Invoke-Godot -GodotArgs (@("--path", $Root) + $pass))
    }
}
