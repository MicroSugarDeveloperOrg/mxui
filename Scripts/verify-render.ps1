#Requires -Version 5.1
<#
.SYNOPSIS
Run Render contracts, offscreen and Node regressions; optionally build platform bridges.
.DESCRIPTION
Uses existing restored packages by default. Pass -Restore to allow restore.
Exit 0 means the selected automatic checks passed, not that native rendering was verified.
#>
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Restore,
    [switch]$SkipWinForms,
    [switch]$DisableSourceLink,
    [ValidateSet('All', 'WinForms', 'Android', 'iOS', 'macOS', 'WinUI', 'GTK', 'GTK4', 'Wasm')]
    [string[]]$BuildBridges = @(),
    [string]$ResultsRoot = 'TestResults/render-validation'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# In PowerShell 7, native nonzero exit codes are handled explicitly below.
$PSNativeCommandUseErrorActionPreference = $false
$repoRoot = Split-Path -Parent $PSScriptRoot
if (-not [IO.Path]::IsPathRooted($ResultsRoot)) { $ResultsRoot = Join-Path $repoRoot $ResultsRoot }
$runName = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
$runDirectory = Join-Path $ResultsRoot $runName
$null = New-Item -ItemType Directory -Path $runDirectory -Force
$steps = [Collections.Generic.List[object]]::new()
$started = [DateTime]::UtcNow
$onWindows = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT

function Add-Skipped([string]$Name, [string]$Reason) {
    $steps.Add([pscustomobject]@{ name = $Name; status = 'Skipped'; reason = $Reason })
}

function Invoke-Check {
    param([string]$Name, [string]$Program, [string[]]$Arguments, [string]$TestFormat = '')
    $log = Join-Path $runDirectory ($Name + '.log')
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $result = [ordered]@{
        name = $Name; status = 'Failed'; program = $Program; arguments = $Arguments
        exitCode = $null; durationSeconds = 0; log = $log; reason = ''; tests = $null
    }
    Write-Host "`n>>> $Name"
    try {
        $command = Get-Command $Program -CommandType Application -ErrorAction Stop | Select-Object -First 1
        # Windows PowerShell converts native stderr into ErrorRecords. Keep collecting output,
        # then judge success using the actual exit code, never the presence of stderr alone.
        $savedPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            # Native invocation updates the global automatic variable. A local variable
            # of the same name would shadow it and incorrectly report an empty exit code.
            $global:LASTEXITCODE = $null
            & $command.Source @Arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
            $result.exitCode = $global:LASTEXITCODE
        }
        finally { $ErrorActionPreference = $savedPreference }
        if ($null -eq $result.exitCode -or $result.exitCode -ne 0) {
            throw "Command failed (exit code: $($result.exitCode)). See $log"
        }
        if ($TestFormat -eq 'trx') {
            $trxPath = Join-Path $runDirectory ($Name + '.trx')
            [xml]$trx = Get-Content -LiteralPath $trxPath -Raw
            $counters = $trx.SelectSingleNode("//*[local-name()='Counters']")
            if ($null -eq $counters -or [int]$counters.total -le 0 -or
                [int]$counters.executed -le 0 -or [int]$counters.passed -le 0 -or [int]$counters.failed -ne 0) {
                throw 'TRX did not confirm a nonempty, successful test run.'
            }
            $result.tests = @{ total = [int]$counters.total; passed = [int]$counters.passed; failed = [int]$counters.failed }
            $result.trx = $trxPath
        }
        elseif ($TestFormat -eq 'tap') {
            $output = Get-Content -LiteralPath $log -Raw
            $total = [regex]::Match($output, '(?m)^# tests (\d+)\s*$')
            $passed = [regex]::Match($output, '(?m)^# pass (\d+)\s*$')
            $failed = [regex]::Match($output, '(?m)^# fail (\d+)\s*$')
            if (-not $total.Success -or -not $passed.Success -or -not $failed.Success -or
                [int]$total.Groups[1].Value -le 0 -or [int]$passed.Groups[1].Value -le 0 -or
                [int]$failed.Groups[1].Value -ne 0) { throw 'TAP did not confirm a nonempty, successful test run.' }
            $result.tests = @{ total = [int]$total.Groups[1].Value; passed = [int]$passed.Groups[1].Value; failed = [int]$failed.Groups[1].Value }
        }
        $result.status = 'Passed'
    }
    catch {
        $result.reason = $_.Exception.Message
        $result.reason | Out-File -LiteralPath $log -Append
        Write-Host "FAILED: $($result.reason)" -ForegroundColor Red
    }
    finally {
        $watch.Stop()
        $result.durationSeconds = [Math]::Round($watch.Elapsed.TotalSeconds, 2)
        $steps.Add([pscustomobject]$result)
    }
}

$common = @('-m:1', '-v:minimal', '--configuration', $Configuration)
if (-not $Restore) { $common += '--no-restore' }
if ($DisableSourceLink) { $common += '-p:SourceLinkEnabled=false' }
$pending = @(
    'Real browser: DPR, tab visibility, detach/reattach, native RAF and memory behavior.',
    'Native windows/devices: rendering, DPI, surface generation, native fault injection and resource lifetime.'
)
Push-Location $repoRoot
try {
    # Wasm.ContractTests / iOS.ContractTests / macOS.ContractTests / Android.ContractTests
    # 都是纯逻辑测试（各自消息框桥的"按钮组合 → 该出现哪些按钮 / 各自回报什么"、"正文合成"、
    # "按钮顺序"与"槽位指派"），只碰 BCL 与 Core 的类型，
    # 不需要浏览器、也不需要 Apple / Android 运行时，所以在 Linux 与 Windows 上都跑。
    # 四者都靠**源码链接**（不是 ProjectReference）拿到被测文件，但理由不同：
    #   Wasm    —— Mxui.Wasm 的 SupportedOSPlatform("browser") 会传染 CA1416，Release 下变成错误；
    #   iOS     —— Mxui.iOS 是 net10.0-ios，本工程是 net10.0，**根本引用不了**（TFM 不兼容）；
    #   macOS   —— 同上，Mxui.macOS 是 net10.0-macos（与 iOS 同一类原因，措辞别互相照抄）；
    #   Android —— 同上，Mxui.Android 是 net10.0-android。
    #              ⚠️ 但 Android 有一处不同，别以为"能编译就能引用"：本机 Windows **能编译**
    #              Mxui.Android（走 Scripts/build-android.sh；"恒报 XA5300" 是 PATHEXT 的误报），
    #              可一旦把本工程改成 net10.0-android 就**只能在设备上跑**、开发机一条都执行不了。
    #              详见各自 csproj 的注释。
    #
    # 注：macOS.ContractTests 与 Android.ContractTests 里各有一条会去读**参考程序集**
    # （只读元数据，不加载程序集）来钉住平台常量 —— 前者钉 NSAlertButtonReturn 的数值，
    # 后者钉 DialogInterface 的三个按钮 id 与 AlertDialogIcon；
    # 装不到对应参考包的机器上它们判 Inconclusive（CI 的 Linux job 属于这种情况），不算失败。
    foreach ($suite in @('Core.ContractTests', 'Wasm.ContractTests', 'iOS.ContractTests', 'macOS.ContractTests', 'Android.ContractTests', 'WinForms.Render.Tests')) {
        if ($suite -eq 'WinForms.Render.Tests' -and ($SkipWinForms -or -not $onWindows)) {
            $reason = if ($SkipWinForms) { 'Explicitly skipped with -SkipWinForms.' } else { 'Requires Windows.' }
            Add-Skipped $suite $reason
            continue
        }
        $project = "Source/Tests/$suite/$suite.csproj"
        $arguments = @('test', $project) + $common + @('--logger', "trx;LogFileName=$suite.trx", '--results-directory', $runDirectory)
        Invoke-Check $suite 'dotnet' $arguments 'trx'
    }
    # Discover ordinary Node suites so new protocol tests cannot miss CI merely
    # because a fixed filename list was not updated. Real browser suites retain
    # their explicit environment gates and are reported separately here.
    $nodeSuites = @(Get-ChildItem -LiteralPath 'Source/Tests/Wasm.Render.Tests' -Filter '*.test.mjs' -File | Sort-Object Name)
    if ($nodeSuites.Count -eq 0) { throw 'No Wasm Node test suites were discovered.' }
    foreach ($file in $nodeSuites) {
        $suite = $file.Name -replace '\.test\.mjs$', ''
        if ($file.Name.StartsWith('browser-', [StringComparison]::Ordinal)) {
            Add-Skipped "Wasm-$suite" 'Requires a dedicated real-browser gate; not part of the ordinary Node run.'
            continue
        }
        Invoke-Check "Wasm-$suite" 'node' @('--test-reporter=tap', $file.FullName) 'tap'
    }
    if ($BuildBridges -contains 'All') { $BuildBridges = @('WinForms', 'Android', 'iOS', 'macOS', 'WinUI', 'GTK', 'GTK4', 'Wasm') }
    if ($BuildBridges.Count -eq 0) { Add-Skipped 'Bridge-builds' 'Optional; select with -BuildBridges.' }
    foreach ($platform in ($BuildBridges | Select-Object -Unique)) {
        $project = "Source/Bridges/Mxui.$platform.Render/Mxui.$platform.Render.csproj"
        Invoke-Check "Build-$platform" 'dotnet' (@('build', $project) + $common)
    }
}
finally { Pop-Location }

$failedChecks = @($steps | Where-Object status -eq 'Failed').Count
$report = [ordered]@{
    schemaVersion = 1; repository = $repoRoot; startedUtc = $started.ToString('o')
    finishedUtc = [DateTime]::UtcNow.ToString('o'); configuration = $Configuration
    restoreEnabled = [bool]$Restore; os = [Environment]::OSVersion.ToString()
    sourceLinkDisabled = [bool]$DisableSourceLink
    powerShell = $PSVersionTable.PSVersion.ToString(); automaticChecksPassed = ($failedChecks -eq 0)
    steps = @($steps.ToArray()); runtimeVerificationPending = $pending
}
$reportPath = Join-Path $runDirectory 'summary.json'
$report | ConvertTo-Json -Depth 8 | Out-File -LiteralPath $reportPath -Encoding utf8
$steps | Select-Object name, status, durationSeconds, reason | Format-Table -AutoSize | Out-Host
Write-Host "Report: $reportPath"
Write-Host 'Native/browser runtime verification remains pending; this script does not perform it.'
if ($failedChecks -gt 0) { exit 1 }
exit 0
