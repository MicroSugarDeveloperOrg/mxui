param(
    [ValidateRange(3, 30)][int]$Rounds = 5,
    [switch]$NoBuild,
    [string]$CompilerCommand = '',
    [string]$BudgetFile = '',
    [string]$ResultsRoot = ''
)
$ErrorActionPreference = 'Stop'
$perfRepository = Split-Path -Parent $PSScriptRoot
if ($env:OS -ne 'Windows_NT') { throw 'Gallery GDI/Skia measurements require Windows.' }
$perfProject = Join-Path $perfRepository 'Source/Tests/WinForms.Render.Tests/WinForms.Render.Tests.csproj'
if (-not $NoBuild) {
    $perfBuild = @('build', $perfProject, '--disable-build-servers', '-m:1', '-v:q')
    if ($CompilerCommand) { $perfBuild += "-p:DrawingStyleCompilerCommand=$CompilerCommand" }
    & dotnet @perfBuild
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
$perfBinary = & dotnet msbuild $perfProject -getProperty:TargetPath -nologo
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if (-not $BudgetFile) { $BudgetFile = Join-Path $PSScriptRoot 'gallery-performance-budgets.json' }
if (-not $ResultsRoot) { $ResultsRoot = Join-Path $perfRepository 'Binary/test/performance-results' }
New-Item -ItemType Directory -Force $ResultsRoot | Out-Null
$perfBudgets = Get-Content -LiteralPath $BudgetFile -Raw | ConvertFrom-Json
$perfMeasurements = @()
foreach ($perfRound in 1..$Rounds) {
    foreach ($perfBackend in @('Gdi', 'Skia')) {
        $perfLog = Join-Path $ResultsRoot "$perfBackend-$perfRound.log"
        # Each test invocation owns a fresh testhost. No concurrent compiler,
        # explicit GC, prewarm or smaller viewport is used to improve numbers.
        & dotnet vstest $perfBinary "/TestCaseFilter:FullyQualifiedName~OrdinaryGalleryBudget$perfBackend" '/Logger:console;verbosity=detailed' *> $perfLog
        if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath $perfLog -Tail 25; exit $LASTEXITCODE }
        $perfLine = Get-Content -LiteralPath $perfLog | Where-Object { $_ -match 'MXUI_GALLERY_MEASURE ' } | Select-Object -Last 1
        if (-not $perfLine) { throw "Missing measurements: $perfLog" }
        $perfData = ($perfLine -replace '^.*MXUI_GALLERY_MEASURE ', '') | ConvertFrom-Json
        if ($perfData.Viewport -ne '1100x1400 DIP @125%') { throw 'Unexpected measurement viewport.' }
        foreach ($perfMetric in $perfData.Measurements) {
            $perfMeasurements += [pscustomobject]@{ Backend = $perfData.Backend; Round = $perfRound; Stage = $perfMetric.Stage; Milliseconds = $perfMetric.Milliseconds; AllocatedBytes = $perfMetric.AllocatedBytes }
        }
        Write-Output "$perfBackend round $perfRound/$Rounds complete."
    }
}
function Get-PerfPercentile([double[]]$Values, [double]$Percentile) {
    $perfSorted = @($Values | Sort-Object)
    if ($Percentile -eq .5 -and $perfSorted.Count % 2 -eq 0) { return ($perfSorted[$perfSorted.Count / 2 - 1] + $perfSorted[$perfSorted.Count / 2]) / 2 }
    return $perfSorted[[Math]::Max(0, [Math]::Ceiling($Percentile * $perfSorted.Count) - 1)]
}
$perfFailures = @()
$perfSummary = foreach ($perfGroup in ($perfMeasurements | Group-Object Backend, Stage)) {
    $perfFirst = $perfGroup.Group[0]
    $perfBudget = $perfBudgets.PSObject.Properties[$perfFirst.Stage].Value
    if ($null -eq $perfBudget) { throw "No budget for $($perfFirst.Stage)." }
    $perfP95 = Get-PerfPercentile @($perfGroup.Group.Milliseconds) .95
    $perfMiB = Get-PerfPercentile @($perfGroup.Group.AllocatedBytes | ForEach-Object { $_ / 1MB }) .95
    $perfPassed = $perfP95 -le $perfBudget.P95Milliseconds -and $perfMiB -le $perfBudget.P95AllocatedMiB
    if (-not $perfPassed) { $perfFailures += "$($perfFirst.Backend)/$($perfFirst.Stage)" }
    [pscustomobject]@{ Backend = $perfFirst.Backend; Stage = $perfFirst.Stage; Samples = $perfGroup.Count; MedianMs = Get-PerfPercentile @($perfGroup.Group.Milliseconds) .5; P95Ms = $perfP95; P95AllocatedMiB = $perfMiB; Passed = $perfPassed }
}
$perfMeasurements | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ResultsRoot 'measurements.json') -Encoding utf8
$perfSummary | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $ResultsRoot 'summary.json') -Encoding utf8
$perfSummary | Format-Table Backend, Stage, Samples, @{ n='Median ms'; e={ '{0:F2}' -f $_.MedianMs } }, @{ n='P95 ms'; e={ '{0:F2}' -f $_.P95Ms } }, @{ n='P95 MiB'; e={ '{0:F2}' -f $_.P95AllocatedMiB } }, Passed -AutoSize
if ($perfFailures.Count) { throw ('Gallery regression budgets exceeded: ' + ($perfFailures -join ', ')) }
