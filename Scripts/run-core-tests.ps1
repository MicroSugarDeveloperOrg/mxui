#Requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateRange(1, 1024)]
    [int] $Shards = [Math]::Max(1, [Math]::Floor([Environment]::ProcessorCount / 2)),

    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',

    [string] $ResultsDirectory = (Join-Path 'TestResults' "core-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))-$PID"),

    [string] $HistorySummary,

    [ValidatePattern('^[1-9][0-9]*(ms|s|m|h)$')]
    [string] $HangTimeout = '5m'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Source/Tests/Core.ContractTests/Core.ContractTests.csproj'
$dotnet = (Get-Command dotnet -CommandType Application | Select-Object -First 1).Source
$results = [IO.Path]::GetFullPath($ResultsDirectory, (Get-Location).ProviderPath)
if ([IO.Directory]::Exists($results) -and (Get-ChildItem -LiteralPath $results -Force | Select-Object -First 1)) {
    throw "Use an empty results directory for this run. Existing results are in $results"
}
[void][IO.Directory]::CreateDirectory($results)
$running = [System.Collections.Generic.List[object]]::new()

function Start-TestProcess([string[]] $Arguments, [string] $LogName) {
    $start = [Diagnostics.ProcessStartInfo]::new($dotnet)
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) {
        [void]$start.ArgumentList.Add($argument)
    }

    $stdout = [IO.File]::Create((Join-Path $results "$LogName.stdout.log"))
    $stderr = [IO.File]::Create((Join-Path $results "$LogName.stderr.log"))
    try {
        $process = [Diagnostics.Process]::Start($start)
        $child = [pscustomobject]@{
            Process = $process
            StartTime = $process.StartTime
            Exit = $process.WaitForExitAsync()
            Stdout = $stdout
            Stderr = $stderr
            OutCopy = $process.StandardOutput.BaseStream.CopyToAsync($stdout)
            ErrCopy = $process.StandardError.BaseStream.CopyToAsync($stderr)
        }
        $running.Add($child)
        return $child
    }
    catch {
        $stdout.Dispose()
        $stderr.Dispose()
        throw
    }
}

function Complete-TestProcess($Child) {
    try {
        [void]$Child.Exit.GetAwaiter().GetResult()
        [void]$Child.OutCopy.GetAwaiter().GetResult()
        [void]$Child.ErrCopy.GetAwaiter().GetResult()
        return [pscustomobject]@{
            ExitCode = $Child.Process.ExitCode
            Seconds = [Math]::Round(($Child.Process.ExitTime - $Child.StartTime).TotalSeconds, 3)
        }
    }
    finally {
        $Child.Stdout.Dispose()
        $Child.Stderr.Dispose()
        $Child.Process.Dispose()
        [void]$running.Remove($Child)
    }
}

function Get-TestNames([string] $Assembly, [string] $Name, [string] $Filter) {
    $list = Join-Path $results "$Name.tests.txt"
    # VSTest writes fully qualified names directly from the compiled DLL.
    $arguments = @('vstest', $Assembly, '/ListFullyQualifiedTests', "/ListTestsTargetPath:$list")
    if ($Filter) { $arguments += "/TestCaseFilter:$Filter" }
    $completed = Complete-TestProcess (Start-TestProcess $arguments "$Name-discovery")
    if ($completed.ExitCode -ne 0 -or -not [IO.File]::Exists($list)) {
        throw "Test discovery failed. See $results"
    }
    $names = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($test in [IO.File]::ReadLines($list)) {
        if ($test.Trim()) { [void]$names.Add($test.Trim()) }
    }
    if ($names.Count -eq 0) { throw "Test discovery selected zero methods for $Name. See $list" }
    return ,$names
}

function Get-TestClass([string] $TestName) {
    $separator = $TestName.LastIndexOf('.')
    if ($separator -lt 1) { throw "Invalid fully qualified test name $TestName" }
    return $TestName.Substring(0, $separator)
}

function Read-ShardHistory([string] $Path) {
    $file = (Resolve-Path -LiteralPath $Path).ProviderPath
    $bytes = [IO.File]::ReadAllBytes($file)
    $previous = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xFEFF) | ConvertFrom-Json -AsHashtable
    if ($previous.ClassTimingVersion -ne 1 -or $previous.ClassDurationTicks -isnot [System.Collections.IDictionary] -or
        $previous.Total -le 0 -or $previous.Failed -ne 0 -or $previous.Other -ne 0 -or -not $previous.Runs -or
        ($previous.Runs | Where-Object { $_.ExitCode -ne 0 -or $_.MissingMethods.Count -gt 0 -or
            $_.UnexpectedMethods.Count -gt 0 -or $_.PowerThrottlingRestored -eq $false })) {
        throw "Use the summary.json of a complete successful run with per-class timings. Invalid history: $file"
    }

    $durations = [System.Collections.Generic.Dictionary[string, long]]::new([StringComparer]::Ordinal)
    foreach ($entry in $previous.ClassDurationTicks.GetEnumerator()) {
        if (($entry.Value -isnot [long] -and $entry.Value -isnot [int]) -or $entry.Value -le 0) {
            throw "Invalid class duration for '$($entry.Key)' in $file"
        }
        $durations.Add($entry.Key, $entry.Value)
    }
    return [pscustomobject]@{
        Sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
        Durations = $durations
    }
}

function Get-ClassAssignments([string[]] $ClassNames, [int] $Count, $History) {
    $assignments = [System.Collections.Generic.Dictionary[string, int]]::new([StringComparer]::Ordinal)
    [Array]::Sort($ClassNames, [StringComparer]::Ordinal)
    if ($null -ne $History) {
        $loads = [double[]]::new($Count)
        $known = $ClassNames | Where-Object { $History.ContainsKey($_) } |
            Sort-Object -Stable -Descending -Property { $History[$_] }
        foreach ($class in $known) {
            $index = 0
            for ($i = 1; $i -lt $Count; $i++) {
                if ($loads[$i] -lt $loads[$index]) { $index = $i }
            }
            $assignments.Add($class, $index)
            $loads[$index] += $History[$class]
        }
    }

    foreach ($class in $ClassNames) {
        if ($assignments.ContainsKey($class)) { continue }
        $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($class)))
        $assignments.Add($class, [Convert]::ToUInt32($hash.Substring(0, 8), 16) % $Count)
    }
    return ,$assignments
}

function Add-ClassTimings($Report, $ClassesById, $ClassDurations) {
    foreach ($result in $Report.TestRun.Results.UnitTestResult) {
        if ($result.outcome -eq 'NotExecuted' -or -not $ClassesById.ContainsKey([string]$result.testId)) { continue }
        $duration = [TimeSpan]::Zero
        if ([TimeSpan]::TryParseExact($result.duration, 'c', [Globalization.CultureInfo]::InvariantCulture, [ref]$duration) -and
            $duration.Ticks -gt 0) {
            $class = $ClassesById[[string]$result.testId]
            if (-not $ClassDurations.ContainsKey($class)) { $ClassDurations.Add($class, 0L) }
            $ClassDurations[$class] += $duration.Ticks
        }
    }
}

function Start-TestRun([string] $Name, [string] $Filter, $Expected, [bool] $Performance) {
    $settings = Join-Path $results "$Name.runsettings"
    # Keep the filter in XML so the Windows command line limit cannot truncate a shard.
    [xml]$xml = '<RunSettings><RunConfiguration><MaxCpuCount>1</MaxCpuCount><DisableParallelization>true</DisableParallelization><TestCaseFilter/><EnvironmentVariables><MXUI_CORE_PERFORMANCE_RUN>0</MXUI_CORE_PERFORMANCE_RUN></EnvironmentVariables></RunConfiguration></RunSettings>'
    $xml.RunSettings.RunConfiguration.TestCaseFilter = $Filter
    $powerLog = $null
    if ($Performance) {
        $environment = $xml.RunSettings.RunConfiguration.EnvironmentVariables
        $environment.MXUI_CORE_PERFORMANCE_RUN = '1'
        if ($IsWindows) {
            $powerLog = Join-Path $results 'performance-power-throttling.log'
            $path = $xml.CreateElement('MXUI_CORE_POWER_THROTTLING_LOG')
            $path.InnerText = $powerLog
            [void]$environment.AppendChild($path)
        }
    }
    $xml.Save($settings)

    $arguments = @('test', $project, '--no-build', '--no-restore', '-c', $Configuration,
        '--settings', $settings, '--results-directory', $results, '--logger', "trx;LogFileName=$Name.trx",
        '--blame-hang-timeout', $HangTimeout, '--blame-hang-dump-type', 'none')
    return [pscustomobject]@{
        Name = $Name; Child = (Start-TestProcess $arguments $Name); Expected = $Expected; PowerLog = $powerLog
    }
}

function Complete-TestRun($Run, $ClassDurations) {
    $completed = Complete-TestProcess $Run.Child
    $trx = Join-Path $results "$($Run.Name).trx"
    $row = [ordered]@{
        Name = $Run.Name; Total = 0; Passed = 0; Failed = 0; Skipped = 0; Other = 0
        Seconds = $completed.Seconds; ExitCode = $completed.ExitCode
        MissingMethods = @(); UnexpectedMethods = @(); Trx = [IO.Path]::GetFileName($trx)
    }
    if ($Run.PowerLog) {
        $row.PowerThrottlingLog = [IO.Path]::GetFileName($Run.PowerLog)
        $row.PowerThrottlingRestored = [IO.File]::Exists($Run.PowerLog) -and
            ([IO.File]::ReadAllLines($Run.PowerLog) -ccontains 'Restored=True')
    }
    if (-not [IO.File]::Exists($trx)) {
        # An aborted runner can exit before the logger has a chance to write TRX.
        $row.MissingMethods = @($Run.Expected | Sort-Object)
    }
    else {
        [xml]$report = Get-Content -LiteralPath $trx -Raw
        $counts = $report.TestRun.ResultSummary.Counters
        foreach ($key in @('Total', 'Passed', 'Failed')) {
            $row[$key] = [int]$counts.GetAttribute($key.ToLowerInvariant())
        }
        # VSTest can write NotExecuted result rows with a zero notExecuted counter.
        $row.Skipped = @($report.TestRun.Results.UnitTestResult | Where-Object { $_.outcome -eq 'NotExecuted' }).Count
        $row.Other = $row.Total - $row.Passed - $row.Failed - $row.Skipped

        $observed = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        if ($null -ne $ClassDurations) {
            $classesById = [System.Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
        }
        foreach ($definition in $report.TestRun.TestDefinitions.UnitTest) {
            $method = $definition.TestMethod
            if ($method) {
                $class = ($method.className -split ',', 2)[0]
                [void]$observed.Add("$class.$($method.name)")
                if ($null -ne $ClassDurations) { $classesById[[string]$definition.id] = $class }
            }
        }
        $row.MissingMethods = @($Run.Expected | Where-Object { -not $observed.Contains($_) } | Sort-Object)
        $row.UnexpectedMethods = @($observed | Where-Object { -not $Run.Expected.Contains($_) } | Sort-Object)
        if ($null -ne $ClassDurations) { Add-ClassTimings $report $classesById $ClassDurations }
    }

    return [pscustomobject]$row
}

$history = if ($HistorySummary) { Read-ShardHistory $HistorySummary }
$clock = [Diagnostics.Stopwatch]::StartNew()
Push-Location $root
try {
    $assembly = & $dotnet msbuild $project -nologo "-p:Configuration=$Configuration" -getProperty:TargetPath
    if ($LASTEXITCODE -ne 0 -or -not $assembly -or -not [IO.File]::Exists([string]$assembly)) {
        throw "Build Core.ContractTests with -c $Configuration before running this script."
    }

    $all = Get-TestNames $assembly 'all' ''
    $performance = Get-TestNames $assembly 'performance' 'TestCategory=Performance'
    $functional = @($all | Where-Object { -not $performance.Contains($_) })
    $classNames = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($test in $functional) { [void]$classNames.Add((Get-TestClass $test)) }
    $classes = Get-ClassAssignments @($classNames) $Shards $history.Durations

    $expected = @{}
    foreach ($test in $functional) {
        $index = $classes[(Get-TestClass $test)]
        if (-not $expected.ContainsKey($index)) {
            $expected[$index] = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        }
        [void]$expected[$index].Add($test)
    }
    if (-not $performance.IsSubsetOf($all) -or $expected.Count -eq 0) {
        throw 'Core discovery did not produce a valid functional and performance split.'
    }

    $runs = foreach ($index in ($expected.Keys | Sort-Object)) {
        $terms = $classes.Keys | Where-Object { $classes[$_] -eq $index } | Sort-Object | ForEach-Object {
            'ClassName=' + $_.Replace(',', '%2C')
        }
        Start-TestRun ('functional-{0:000}' -f $index) "TestCategory!=Performance&($($terms -join '|'))" $expected[$index] $false
    }
    $classDurations = [System.Collections.Generic.Dictionary[string, long]]::new([StringComparer]::Ordinal)
    $rows = @(foreach ($run in $runs) { Complete-TestRun $run $classDurations })
    $rows += Complete-TestRun (Start-TestRun 'performance' 'TestCategory=Performance' $performance $true)

    $orderedDurations = [System.Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
    [string[]]$timedClasses = @($classDurations.Keys)
    [Array]::Sort($timedClasses, [StringComparer]::Ordinal)
    foreach ($class in $timedClasses) { $orderedDurations.Add($class, $classDurations[$class]) }
    $summary = [pscustomobject]@{
        Configuration = $Configuration
        Shards = $Shards
        Assignment = if ($history) { 'History' } else { 'Hash' }
        HistorySha256 = $history.Sha256
        ClassesWithHistory = if ($history) { @($classNames | Where-Object { $history.Durations.ContainsKey($_) }).Count } else { 0 }
        FunctionalClasses = $classes.Count
        ClassTimingVersion = 1
        ClassDurationTicks = $orderedDurations
        FunctionalShardsRun = $expected.Count
        DiscoveredMethods = $all.Count
        PerformanceMethods = $performance.Count
        Seconds = [Math]::Round($clock.Elapsed.TotalSeconds, 3)
        Total = [int]($rows | Measure-Object Total -Sum).Sum
        Passed = [int]($rows | Measure-Object Passed -Sum).Sum
        Failed = [int]($rows | Measure-Object Failed -Sum).Sum
        Skipped = [int]($rows | Measure-Object Skipped -Sum).Sum
        Other = [int]($rows | Measure-Object Other -Sum).Sum
        Runs = $rows
    }
    $summary | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $results 'summary.json')
    $rows | Format-Table Name, Total, Passed, Failed, Skipped, Other, Seconds, ExitCode
    Write-Host "Results in $results"
    if ($rows | Where-Object { $_.ExitCode -ne 0 -or $_.Failed -ne 0 -or $_.Other -ne 0 -or
            $_.MissingMethods.Count -gt 0 -or $_.UnexpectedMethods.Count -gt 0 -or $_.PowerThrottlingRestored -eq $false }) {
        exit 1
    }
}
finally {
    foreach ($child in @($running.ToArray())) {
        if (-not $child.Process.HasExited) { $child.Process.Kill($true) }
        [void](Complete-TestProcess $child)
    }
    Pop-Location
}
