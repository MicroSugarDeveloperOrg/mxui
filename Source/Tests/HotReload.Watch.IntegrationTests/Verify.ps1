param([int]$TimeoutSeconds = 90)
$ErrorActionPreference = 'Stop'
$taskRepository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$taskProject = Join-Path $PSScriptRoot 'HotReload.Watch.IntegrationTests.csproj'
$taskToolProject = Join-Path $taskRepository 'Source/Tools/Mxui.HotReload.Watch/Mxui.HotReload.Watch.csproj'
$taskOutput = Join-Path $taskRepository 'Binary/hotreload-check'
[IO.Directory]::CreateDirectory($taskOutput) | Out-Null
$taskFiles = @('Probe.mxaml', 'Probe.mxcss', 'Template.mxaml', 'Program.cs')
$taskOriginal = @{}
foreach ($taskFile in $taskFiles) { $taskOriginal[$taskFile] = [IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $taskFile)) }
$taskProcess = $null
$taskStdout = Join-Path $taskOutput 'watch.log'
$taskStderr = Join-Path $taskOutput 'watch.err.log'
$taskRecords = [Collections.Generic.List[object]]::new()
function Read-TaskLog { (Get-Content -LiteralPath $taskStdout -Raw -ErrorAction SilentlyContinue) + (Get-Content -LiteralPath $taskStderr -Raw -ErrorAction SilentlyContinue) }
function Wait-TaskLog([string]$pattern) {
    $taskDeadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    do {
        $taskLog = Read-TaskLog
        if ($taskLog -match $pattern) { return $taskLog }
        if ($taskProcess.HasExited) { throw "Watch tool exited: $taskLog" }
        [Threading.Thread]::Sleep(150)
    } while ([DateTime]::UtcNow -lt $taskDeadline)
    throw "Timed out waiting for '$pattern': $taskLog"
}
function Change-TaskFile([string]$file, [string]$old, [string]$new) {
    $taskPath = Join-Path $PSScriptRoot $file
    $taskText = [IO.File]::ReadAllText($taskPath)
    if (!$taskText.Contains($old)) { throw "Expected test marker missing: $file / $old" }
    [IO.File]::WriteAllText($taskPath, $taskText.Replace($old, $new), [Text.UTF8Encoding]::new($false))
}
try {
    Push-Location $taskRepository
    try {
        & dotnet build Source/Tools/Mxui.HotReload.Watch/Mxui.HotReload.Watch.csproj -c Debug -v:q -m:1 *> (Join-Path $taskOutput 'tool-build.log')
        if ($LASTEXITCODE -ne 0) { throw 'Watch tool build failed.' }
        $taskTool = (& dotnet msbuild $taskToolProject -nologo -property:Configuration=Debug -getProperty:TargetPath).Trim()
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $taskTool)) { throw 'Could not resolve the built Watch tool.' }
    } finally { Pop-Location }
    $taskProcess = Start-Process -FilePath (Get-Command dotnet).Source -ArgumentList @('"' + $taskTool + '"', '"' + $taskProject + '"') -WorkingDirectory $taskRepository -WindowStyle Hidden -RedirectStandardOutput $taskStdout -RedirectStandardError $taskStderr -PassThru
    $taskLog = Wait-TaskLog 'PROBE pid=(\d+) n=0 supported=True title=MARKUP_BEFORE'
    $taskProbeId = [regex]::Match($taskLog, 'PROBE pid=(\d+) n=0').Groups[1].Value
    $taskPrefix = "PROBE pid=$taskProbeId n=\d+ supported=True"
    $taskState = 'text=USER_EDIT selection=2,7 focus=True'
    # The probe can print before dotnet-watch has subscribed to generated files.
    $null = Wait-TaskLog 'Waiting for changes'
    $taskWatch = [Diagnostics.Stopwatch]::StartNew()
    Change-TaskFile 'Probe.mxaml' 'MARKUP_BEFORE' 'MARKUP_AFTER'
    $null = Wait-TaskLog "$taskPrefix title=MARKUP_AFTER .* $taskState"
    $taskRecords.Add(@{ Change = 'mxaml'; Milliseconds = $taskWatch.ElapsedMilliseconds })
    $taskWatch.Restart()
    Change-TaskFile 'Probe.mxcss' 'font-size: 21' 'font-size: 29'
    $null = Wait-TaskLog "$taskPrefix title=MARKUP_AFTER size=29 .* $taskState"
    $taskRecords.Add(@{ Change = 'mxcss'; Milliseconds = $taskWatch.ElapsedMilliseconds })
    $taskWatch.Restart()
    Change-TaskFile 'Template.mxaml' 'TEMPLATE_BEFORE' 'TEMPLATE_AFTER'
    $null = Wait-TaskLog "$taskPrefix title=MARKUP_AFTER size=29 template=TEMPLATE_AFTER $taskState"
    $taskRecords.Add(@{ Change = 'template'; Milliseconds = $taskWatch.ElapsedMilliseconds })
    $taskWatch.Restart()
    Change-TaskFile 'Program.cs' 'CSHARP_BEFORE' 'CSHARP_AFTER'
    $null = Wait-TaskLog "$taskPrefix title=MARKUP_AFTER size=29 template=TEMPLATE_AFTER $taskState csharp=CSHARP_AFTER"
    $taskRecords.Add(@{ Change = 'csharp'; Milliseconds = $taskWatch.ElapsedMilliseconds })
    Change-TaskFile 'Probe.mxaml' '<DrawingTextBlock' '<UnavailableWidget'
    $null = Wait-TaskLog 'Mxui: generation failed'
    Change-TaskFile 'Program.cs' 'CSHARP_AFTER' 'CSHARP_DURING_ERROR'
    $null = Wait-TaskLog "$taskPrefix title=MARKUP_AFTER size=29 template=TEMPLATE_AFTER $taskState csharp=CSHARP_DURING_ERROR"
    Change-TaskFile 'Probe.mxaml' '<UnavailableWidget' '<DrawingTextBlock'
    Change-TaskFile 'Probe.mxaml' 'MARKUP_AFTER' 'MARKUP_RECOVERED'
    $taskLog = Wait-TaskLog "$taskPrefix title=MARKUP_RECOVERED size=29 template=TEMPLATE_AFTER $taskState csharp=CSHARP_DURING_ERROR"
    if ($taskLog.Contains('PROBE_ERROR')) { throw $taskLog }
    if ([regex]::Matches($taskLog, 'PROBE pid=(\d+)') | Where-Object { $_.Groups[1].Value -ne $taskProbeId }) { throw 'Unexpected process restart.' }
    if (@($taskRecords | Where-Object { $_.Milliseconds -gt 30000 }).Count -gt 0) { throw 'Hot Reload end-to-end update exceeded the 30 second development-tool budget.' }
    $taskRecords | ConvertTo-Json | Set-Content (Join-Path $taskOutput 'timings.json')
    Write-Output "PASS: same process $taskProbeId, C#/mxaml/mxcss/template, state preservation, invalid markup last-good and recovery."
    $taskRecords | Format-Table
} finally {
    try {
        if ($taskProcess -and !$taskProcess.HasExited) {
            if ($PSVersionTable.PSVersion.Major -ge 6) { $taskProcess.Kill($true) }
            else { & taskkill.exe /PID $taskProcess.Id /T /F | Out-Null }
            $taskProcess.WaitForExit()
        }
    } finally {
        foreach ($taskFile in $taskFiles) { [IO.File]::WriteAllBytes((Join-Path $PSScriptRoot $taskFile), $taskOriginal[$taskFile]) }
    }
}