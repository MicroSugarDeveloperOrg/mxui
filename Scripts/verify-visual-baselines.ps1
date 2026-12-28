#Requires -Version 7.2
[CmdletBinding()]
param(
    [switch]$Update,
    [switch]$CaptureComparison,
    [switch]$NoBuild,
    [string]$CompilerCommand = '',
    [ValidateSet('All', 'Basic', 'Components', 'Motion')][string]$Suite = 'All',
    [ValidateSet('All', 'Legacy', 'Renderer', 'Layout', 'Motion', 'Theme', 'ButtonFont')][string]$Tier = 'All',
    [ValidateSet('All', 'Skia', 'Gdi', 'Direct2D', 'Win2D')][string]$Renderer = 'All',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [string]$ResultsDirectory,
    [string]$ExtensionsRoot = $env:MXUI_EXTENSIONS_SOURCE_ROOT
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
if (!$ExtensionsRoot) { $ExtensionsRoot = Join-Path (Split-Path $repo -Parent) 'mxui-extensions' }
$ExtensionsRoot = [IO.Path]::GetFullPath($ExtensionsRoot)
if (!(Test-Path "$ExtensionsRoot/Source/Tests")) { throw 'Specify the mxui-extensions checkout with -ExtensionsRoot.' }

if (!$ResultsDirectory) { $ResultsDirectory = Join-Path $repo 'Binary/test/visual-results' }
$results = [IO.Path]::GetFullPath($ResultsDirectory)
New-Item -ItemType Directory -Path $results -Force | Out-Null
if ($Update -and $Tier -notin @('All', 'Legacy')) { throw 'Only the existing Legacy gate accepts -Update.' }
if ($CaptureComparison -and ($Update -or !$IsWindows -or $Tier -notin @('All', 'Legacy'))) {
    throw 'Comparison evidence requires the Windows Legacy gate and reviewed inputs.'
}
if ($Renderer -ne 'All' -and $Tier -notin @('Renderer', 'Theme', 'ButtonFont')) {
    throw 'Select a renderer with -Tier Renderer, Theme or ButtonFont.'
}
if ($Tier -in @('Theme', 'ButtonFont') -and $Renderer -in @('Direct2D', 'Win2D')) {
    throw 'The first software theme and button font contracts run on Skia or GDI.'
}
if (!$IsWindows -and ($Update -or $Tier -eq 'Legacy' -or $Renderer -in @('Gdi', 'Direct2D', 'Win2D'))) {
    throw 'The selected legacy or native Windows visual gate requires Windows.'
}

$plan = [Collections.Generic.List[object]]::new()
function Add-Gate($name, $project, $filter, $expected = 0) {
    $plan.Add([pscustomobject]@{ Name=$name; Project=$project; Filter=$filter; Expected=$expected })
}
$localization = 'Localization.Tests'
$win = 'WinForms.Fonts.Tests'
$gpu = 'Workbench.RenderComparison.Tests'
$onlyLegacy = $Update -or $Tier -eq 'Legacy' -or
    ($PSBoundParameters.ContainsKey('Suite') -and !$PSBoundParameters.ContainsKey('Tier'))
if (($onlyLegacy -or $Tier -eq 'All') -and $IsWindows) {
    $legacyFilter = switch ($Suite) {
        'Basic' { 'FullyQualifiedName~RepresentativeControlsMatchReviewedPixelsAndGeometry|FullyQualifiedName~PixelComparisonDetectsOnePixelShiftsAndShortBorderGaps' }
        'Components' { 'FullyQualifiedName~ExtendedComponentMatrix' }
        'Motion' { 'FullyQualifiedName~ComponentMotionKeyframes' }
        default { 'FullyQualifiedName~VisualBaselineTests' }
    }
    $legacyCount = switch ($Suite) { 'Basic' { 17 }; 'Components' { 32 }; 'Motion' { 8 }; default { 57 } }
    Add-Gate "visual-$Suite" $win $legacyFilter $legacyCount
}
if ($onlyLegacy -and !$IsWindows) { throw 'The existing WinForms visual gate requires Windows.' }
if (!$onlyLegacy) {
    if ($Tier -in @('All', 'Renderer')) {
        if ($Renderer -in @('All', 'Skia')) { Add-Gate 'text-skia' $localization 'FullyQualifiedName~VisualTierSkiaTests.TextMatrix' 12 }
        if ($IsWindows) {
            if ($Renderer -in @('All', 'Gdi')) { Add-Gate 'text-gdi' $win 'FullyQualifiedName~VisualTierGdiTests.TextMatrix' 12 }
            if ($Renderer -in @('All', 'Direct2D')) { Add-Gate 'text-direct2d' $gpu 'FullyQualifiedName~GpuTextVisualTierTests.Direct2DTextMatrix' 12 }
            if ($Renderer -in @('All', 'Win2D')) { Add-Gate 'text-win2d' $gpu 'FullyQualifiedName~GpuTextVisualTierTests.Win2DTextMatrix' 12 }
        }
    }
    if ($Tier -in @('All', 'Layout')) {
        Add-Gate 'layout' $localization 'TestCategory=VisualTierLayout' 7
        Add-Gate 'popup-layout-skia' $localization 'TestCategory=VisualTierPopupLayout' 16
        if ($IsWindows) { Add-Gate 'popup-layout-gdi' $win 'TestCategory=VisualTierPopupLayout' 16 }
    }
    if ($Tier -in @('All', 'Motion')) {
        Add-Gate 'motion-skia' $localization 'TestCategory=VisualTierMotion' 4
        if ($IsWindows) { Add-Gate 'motion-gdi' $win 'TestCategory=VisualTierMotion' 4 }
    }
    if ($Tier -in @('All', 'Theme')) {
        if ($Renderer -in @('All', 'Skia')) { Add-Gate 'theme-skia' $localization 'TestCategory=VisualTierTheme' 8 }
        if ($IsWindows -and $Renderer -in @('All', 'Gdi')) { Add-Gate 'theme-gdi' $win 'TestCategory=VisualTierTheme' 8 }
    }
    if ($Tier -eq 'ButtonFont') {
        if ($Renderer -in @('All', 'Skia')) { Add-Gate 'button-font-skia' $localization 'TestCategory=VisualTierButtonFont' 4 }
        if ($IsWindows -and $Renderer -in @('All', 'Gdi')) { Add-Gate 'button-font-gdi' $win 'TestCategory=VisualTierButtonFont' 4 }
    }
}

$previousUpdate = $env:MXUI_UPDATE_VISUAL_BASELINES
$previousOutput = $env:MXUI_VISUAL_TIER_OUTPUT
$previousEvidence = $env:MXUI_WINFORMS_VISUAL_EVIDENCE
$built = @{}
$report = [Collections.Generic.List[object]]::new()
try {
    foreach ($gate in $plan) {
        $project = Join-Path $ExtensionsRoot "Source/Tests/$($gate.Project)/$($gate.Project).csproj"
        if (!$built.ContainsKey($project)) {
            if (!$NoBuild) {
                $argsBuild = @('build', $project, "-p:MxuiSourceRoot=$repo", '-c', $Configuration, '--disable-build-servers', '-m:1', '-v:q')
                if ($CompilerCommand) { $argsBuild += "-p:DrawingStyleCompilerCommand=$CompilerCommand" }
                & dotnet @argsBuild
                if ($LASTEXITCODE) { throw "Build failed for $($gate.Project)." }
            }
            $binary = & dotnet msbuild $project "-p:MxuiSourceRoot=$repo" "-p:Configuration=$Configuration" -getProperty:TargetPath -nologo
            if ($LASTEXITCODE -or !(Test-Path -LiteralPath $binary -PathType Leaf)) { throw "Missing binary for $($gate.Project)." }
            $built[$project] = $binary
        }
        $trx = "$($gate.Name).trx"
        $trxPath = Join-Path $results $trx
        if (Test-Path -LiteralPath $trxPath) { Remove-Item -LiteralPath $trxPath }
        $env:MXUI_UPDATE_VISUAL_BASELINES = if ($Update) { '1' } else { $null }
        $env:MXUI_VISUAL_TIER_OUTPUT = Join-Path $results "captures/$($gate.Name)"
        $env:MXUI_WINFORMS_VISUAL_EVIDENCE = if ($CaptureComparison -and $gate.Name -like 'visual-*') {
            Join-Path $results "comparison/$($gate.Name)"
        } else { $null }
        & dotnet vstest $built[$project] "/TestCaseFilter:$($gate.Filter)" "/Logger:trx;LogFileName=$trx" "/ResultsDirectory:$results"
        $runExit = $LASTEXITCODE
        $total = $passed = 0
        if (Test-Path -LiteralPath $trxPath -PathType Leaf) {
            [xml]$test = Get-Content -LiteralPath $trxPath -Raw
            $counters = $test.TestRun.ResultSummary.Counters
            $total = [int]$counters.total
            $passed = [int]$counters.passed
        }
        $ok = $runExit -eq 0 -and $total -gt 0 -and $passed -eq $total -and
            (!$gate.Expected -or $gate.Expected -eq $total)
        $report.Add([pscustomobject]@{ Gate=$gate.Name; Filter=$gate.Filter; Total=$total; Passed=$passed; Expected=$gate.Expected; ExitCode=$runExit; Verified=$ok; Trx=$trx; AssemblySha256=(Get-FileHash -Algorithm SHA256 -LiteralPath $built[$project]).Hash })
    }
}
finally {
    $env:MXUI_UPDATE_VISUAL_BASELINES = $previousUpdate
    $env:MXUI_VISUAL_TIER_OUTPUT = $previousOutput
    $env:MXUI_WINFORMS_VISUAL_EVIDENCE = $previousEvidence
}
$unavailable = if (!$IsWindows -and $Renderer -eq 'All') {
    switch ($Tier) {
        'All' { @('Legacy', 'GDI', 'Direct2D', 'Win2D', 'PopupLayoutGdi', 'MotionGdi') }
        'Layout' { @('PopupLayoutGdi') }
        'Motion' { @('MotionGdi') }
        'Renderer' { @('GDI', 'Direct2D', 'Win2D') }
        { $_ -in @('Theme', 'ButtonFont') } { @('GDI') }
    }
} else { @() }
[pscustomobject]@{
    Tier=$Tier; Suite=$Suite; Renderer=$Renderer; Configuration=$Configuration
    SourceCommit=(& git -C $repo rev-parse HEAD); UnavailableOnHost=$unavailable; Runs=@($report.ToArray())
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $results 'visual-tier-summary.json')
if ($unavailable) { Write-Output "Windows validation pending: $($unavailable -join ', ')." }
if (!$report.Count -or ($report | Where-Object { !$_.Verified })) { exit 1 }
