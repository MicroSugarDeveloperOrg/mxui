#Requires -Version 5.1
<#
.SYNOPSIS
编译 mxui 的平台无关核心库与全部平台桥接，作为提交前的本机"可编译性"全检。

.DESCRIPTION
与 CI（.github/workflows/ci.yml 的 Windows job）对齐，但覆盖更全：CI 的桥接清单
已落后于仓库现状（缺 Mxui.macOS.WebView 与 Mxui.Dbus.SystemTheme，且把
Mxui.Dbus.StatusNotifier 记成了 Mxui.StatusNotifier）。本脚本以 Source/Bridges
下的实际工程为准。

分层策略：
  · 第一层：Source/Core 全部库（地基）。任一失败立即中止 —— 桥接全部依赖核心库，
    此时继续编译只会产生成片级联噪音（cannot resolve / Could not find file 等）。
  · 第二层：Source/Bridges 全部桥接。逐个编译、继续跑完全部工程再汇总失败清单，
    一次拿到完整问题列表（与 CI 的 Build all bridges 同纪律）。

缺 workload 的处理：Android / iOS / macOS 桥接需要对应 workload，未安装时 MSBuild
报 NETSDK1147。脚本把它归为"跳过"而不是失败，并在汇总里给出安装命令 —— 既不误报
（环境问题不等于代码问题），也不静默（明确列出本次未验证的平台）。

关于还原：与 Scripts/verify-render.ps1 默认"不还原"相反，本脚本默认允许隐式还原。
它的使用场景是"换机器 / 拉取构建逻辑改动后的第一件事"，此时必须直接跑通；而
Directory.Build.targets 里的自愈护栏已保证"构建逻辑变化 → 过期还原缓存自动废弃重建"，
重复编译的还原 no-op 检查也只花几百毫秒。想跳过时用 -NoRestore。

用法（在仓库根目录）：
  ./Scripts/build.ps1                        # Debug：核心库 + 全部桥接
  ./Scripts/build.ps1 -Configuration Release
  ./Scripts/build.ps1 -Scope Core            # 只编核心库（日常快速验证）
  ./Scripts/build.ps1 -Scope Bridges         # 只编桥接
  ./Scripts/build.ps1 -NoRestore             # 跳过还原
  ./Scripts/build.ps1 -DisableSourceLink     # 与 CI / .vscode 任务一致地关闭 SourceLink

退出码：
  0 = 无工程编译失败（可能有因缺 workload 被跳过的工程，汇总里有清单）
  1 = 存在编译失败

日志：TestResults/build/<时间戳>-<随机>/<工程名>.log（TestResults/ 已在 .gitignore 中）
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [ValidateSet('All', 'Core', 'Bridges')][string]$Scope = 'All',
    [switch]$NoRestore,
    [switch]$DisableSourceLink,
    [string]$LogRoot = 'TestResults/build'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# PowerShell 7 下原生命令的非零退出码不会自动变成终止错误；本脚本按退出码自行判定。
$PSNativeCommandUseErrorActionPreference = $false

$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathRooted($LogRoot)) { $LogRoot = Join-Path $repoRoot $LogRoot }
$runName = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$runDirectory = Join-Path $LogRoot $runName
$null = New-Item -ItemType Directory -Path $runDirectory -Force
$started = [DateTime]::UtcNow

# ── PATHEXT 防御（Windows）───────────────────────────────────────────────────
# 从 Git Bash / msys2 里以 pwsh -File 方式运行时，子进程可能拿不到 PATHEXT，
# 随后 Xamarin.Android 的 JdkInfo.ValidateFile 找不到 jar.exe，ResolveSdks 失败并
# 误报成 XA5300「Android SDK directory could not be found」（与 SDK 无关）。
# 原生 PowerShell / cmd 下 PATHEXT 总是存在，这里只是把 Git Bash 场景补平。
# 完整排查过程见 Scripts/build-android.sh 顶部注释。
if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT -and [string]::IsNullOrEmpty($env:PATHEXT)) {
    $env:PATHEXT = '.COM;.EXE;.BAT;.CMD;.VBS;.VBE;.JS;.JSE;.WSF;.WSH;.MSC'
    Write-Host '已补全 PATHEXT（Git Bash 场景下的 Android 误报防护）。'
}

# ── 工程清单 ─────────────────────────────────────────────────────────────────
# 第一层：核心库。顺序只影响日志观感，各工程自带 ProjectReference 闭包。
$coreProjects = @(
    'Source/Core/Core/Core.csproj'
    'Source/Core/Controls/Controls.csproj'
    'Source/Core/Mxui.Markups/Mxui.Markups.csproj'
    'Source/Core/Render/Render.csproj'
    'Source/Core/DrawControls/DrawControls.csproj'
    'Source/Core/DrawControls.Styles/DrawControls.Styles.csproj'
)

# 第二层：桥接全量。
# Workload 标记用于把"缺 workload"（NETSDK1147）从编译失败里摘出来。
# ⚠️ 维护纪律（与 CI 相同）：某平台暂时性编译失败时，把它从清单里摘出来并在
#    此处记下原因与恢复条件，不要用整体跳过的方式让本脚本失去意义。
$bridgeProjects = @(
    # ---- Android（需要 android workload）----
    @{ Path = 'Source/Bridges/Mxui.Android/Mxui.Android.csproj'; Workload = 'android' }
    @{ Path = 'Source/Bridges/Mxui.Android.Render/Mxui.Android.Render.csproj'; Workload = 'android' }

    # ---- iOS（需要 ios workload；编译不需要 macOS 运行器）----
    @{ Path = 'Source/Bridges/Mxui.iOS/Mxui.iOS.csproj'; Workload = 'ios' }
    @{ Path = 'Source/Bridges/Mxui.iOS.Render/Mxui.iOS.Render.csproj'; Workload = 'ios' }

    # ---- macOS（需要 macos workload，同上）----
    @{ Path = 'Source/Bridges/Mxui.macOS/Mxui.macOS.csproj'; Workload = 'macos' }
    @{ Path = 'Source/Bridges/Mxui.macOS.Render/Mxui.macOS.Render.csproj'; Workload = 'macos' }

    # ---- Windows 系 ----
    @{ Path = 'Source/Bridges/Mxui.WinForms/Mxui.WinForms.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.WinForms.Render/Mxui.WinForms.Render.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.WinUI/Mxui.WinUI.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.WinUI.Render/Mxui.WinUI.Render.csproj'; Workload = '' }

    # ---- Linux 系（桥接库是 netstandard2.0，Windows 上同样可编译）----
    @{ Path = 'Source/Bridges/Mxui.GTK.Native/Mxui.GTK.Native.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.GTK/Mxui.GTK.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.GTK.Render/Mxui.GTK.Render.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.GTK4/Mxui.GTK4.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.GTK4.Render/Mxui.GTK4.Render.csproj'; Workload = '' }

    # ---- WebAssembly ----
    @{ Path = 'Source/Bridges/Mxui.Wasm/Mxui.Wasm.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.Wasm.Render/Mxui.Wasm.Render.csproj'; Workload = '' }

    # ---- 托盘 / 系统主题（Linux DBus 桥接，netstandard2.0，Windows 上可编译）----
    @{ Path = 'Source/Bridges/Mxui.Dbus.StatusNotifier/Mxui.Dbus.StatusNotifier.csproj'; Workload = '' }
    @{ Path = 'Source/Bridges/Mxui.Dbus.SystemTheme/Mxui.Dbus.SystemTheme.csproj'; Workload = '' }
)

$results = [Collections.Generic.List[object]]::new()
$dotnet = Get-Command dotnet -CommandType Application -ErrorAction Stop | Select-Object -First 1

function Invoke-ProjectBuild {
    param(
        [string]$RelativePath,
        [string]$Tier,
        [string]$Workload
    )
    $projectPath = Join-Path $repoRoot $RelativePath
    $projectName = [IO.Path]::GetFileNameWithoutExtension($projectPath)
    $log = Join-Path $runDirectory ($projectName + '.log')

    $arguments = @('build', $projectPath, '--nologo', '-v:minimal', '--configuration', $Configuration)
    if ($NoRestore) { $arguments += '--no-restore' }
    if ($DisableSourceLink) { $arguments += '-p:SourceLinkEnabled=false' }

    Write-Host "`n>>> [$Tier] $RelativePath"
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $status = 'Failed'
    $reason = ''
    try {
        # Windows PowerShell 会把原生 stderr 包装成 ErrorRecord：保持收集，
        # 最后按退出码判定成败（不能以"出现过 stderr"为准）。
        $savedPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            # 原生调用的退出码写在全局自动变量里；同名局部变量会遮蔽它，导致读到空值。
            $global:LASTEXITCODE = $null
            & $dotnet.Source @arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
            $exitCode = $global:LASTEXITCODE
        }
        finally { $ErrorActionPreference = $savedPreference }

        if ($null -eq $exitCode) {
            $reason = '未捕获到 dotnet 退出码'
        }
        elseif ($exitCode -eq 0) {
            $status = 'Passed'
        }
        else {
            # 归类失败原因：先摘"环境缺件"（缺 workload），其余才视为编译失败。
            $logText = ''
            if (Test-Path -LiteralPath $log) { $logText = Get-Content -LiteralPath $log -Raw }
            if ($Workload -and $logText -match 'NETSDK1147') {
                $status = 'Skipped'
                $reason = "缺少 $Workload workload（安装：dotnet workload install $Workload）"
            }
            else {
                # 取日志里第一条带错误码的 MSBuild 错误行作为摘要，方便直接扫汇总。
                $errorLine = ''
                if (Test-Path -LiteralPath $log) {
                    $hit = Select-String -LiteralPath $log -Pattern 'error [A-Z]+\d+' -List | Select-Object -First 1
                    if ($hit) { $errorLine = $hit.Line.Trim() }
                }
                if ($errorLine) { $reason = "退出码 $exitCode；$errorLine" }
                else { $reason = "退出码 $exitCode（详见日志）" }
            }
        }
    }
    catch {
        $reason = $_.Exception.Message
    }
    $watch.Stop()
    $seconds = [Math]::Round($watch.Elapsed.TotalSeconds, 2)

    switch ($status) {
        'Passed' { Write-Host ("    通过（{0}s）" -f $seconds) -ForegroundColor Green }
        'Skipped' { Write-Host ("    跳过：{0}" -f $reason) -ForegroundColor Yellow }
        'Failed' { Write-Host ("    失败：{0}" -f $reason) -ForegroundColor Red }
    }

    $results.Add([pscustomobject]@{
            Tier            = $Tier
            Path            = $RelativePath
            Name            = $projectName
            Status          = $status
            Reason          = $reason
            DurationSeconds = $seconds
            Log             = $log
        })
    return $status
}

# ── 启动信息 ─────────────────────────────────────────────────────────────────
$switchText = @()
if ($NoRestore) { $switchText += 'NoRestore' }
if ($DisableSourceLink) { $switchText += 'DisableSourceLink' }
$switchText = if ($switchText.Count -gt 0) { ' ' + ($switchText -join ' ') } else { '' }
$sdkVersion = (& $dotnet.Source --version | Select-Object -First 1)
Write-Host ("mxui 编译检查：Configuration={0} Scope={1}{2}" -f $Configuration, $Scope, $switchText)
Write-Host ("dotnet SDK：{0}" -f $sdkVersion)
Write-Host ("日志目录：{0}" -f $runDirectory)

# ── 第一层：核心库 ───────────────────────────────────────────────────────────
$coreFailed = $false
if ($Scope -in @('All', 'Core')) {
    Write-Host "`n==== 第一层：核心库（Source/Core，共 $($coreProjects.Count) 个） ===="
    foreach ($project in $coreProjects) {
        $status = Invoke-ProjectBuild -RelativePath $project -Tier 'Core' -Workload ''
        if ($status -eq 'Failed') { $coreFailed = $true }
    }
    if ($coreFailed -and $Scope -eq 'All') {
        Write-Host "`n核心库存在编译失败：桥接全部依赖核心库，继续编译只会产生级联噪音，已跳过桥接层，请先修核心层。" -ForegroundColor Red
    }
}

# ── 第二层：桥接 ─────────────────────────────────────────────────────────────
if ($Scope -in @('All', 'Bridges') -and -not ($coreFailed -and $Scope -eq 'All')) {
    Write-Host "`n==== 第二层：平台桥接（Source/Bridges，共 $($bridgeProjects.Count) 个） ===="
    foreach ($bridge in $bridgeProjects) {
        $null = Invoke-ProjectBuild -RelativePath $bridge.Path -Tier 'Bridges' -Workload $bridge.Workload
    }
}

# ── 汇总 ─────────────────────────────────────────────────────────────────────
$failed = @($results | Where-Object { $_.Status -eq 'Failed' })
$skipped = @($results | Where-Object { $_.Status -eq 'Skipped' })
$passed = @($results | Where-Object { $_.Status -eq 'Passed' })
$totalSeconds = [Math]::Round(([DateTime]::UtcNow - $started).TotalSeconds, 1)

Write-Host "`n==== 编译汇总 ===="
Write-Host ("通过 {0} / 失败 {1} / 跳过 {2}，总用时 {3}s" -f $passed.Count, $failed.Count, $skipped.Count, $totalSeconds)

if ($failed.Count -gt 0) {
    Write-Host "`n失败工程：" -ForegroundColor Red
    foreach ($item in $failed) {
        Write-Host ("  - [{0}] {1}" -f $item.Tier, $item.Path) -ForegroundColor Red
        if ($item.Reason) { Write-Host ("      {0}" -f $item.Reason) }
        Write-Host ("      日志: {0}" -f $item.Log)
    }
}

if ($skipped.Count -gt 0) {
    Write-Host "`n跳过工程（缺 workload，本次未验证对应平台）：" -ForegroundColor Yellow
    foreach ($item in $skipped) {
        Write-Host ("  - {0} → {1}" -f $item.Path, $item.Reason) -ForegroundColor Yellow
    }
}

Write-Host ("`n日志目录：{0}" -f $runDirectory)

if ($failed.Count -gt 0) {
    Write-Host '编译检查失败。' -ForegroundColor Red
    exit 1
}
if ($skipped.Count -gt 0) {
    Write-Host ("全部执行的工程编译通过；{0} 个平台因缺 workload 被跳过（见上）。" -f $skipped.Count) -ForegroundColor Yellow
}
else {
    Write-Host ("全部 {0} 个工程编译通过。" -f $passed.Count) -ForegroundColor Green
}