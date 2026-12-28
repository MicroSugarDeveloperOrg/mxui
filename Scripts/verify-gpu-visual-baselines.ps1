param(
    [switch]$NoBuild,
    [switch]$Update,
    [switch]$CaptureComparison,
    [ValidateSet('Baselines','Transitions','Brushes','All')][string]$Suite='Baselines',
    [ValidateSet('Debug','Release')][string]$Configuration='Debug',
    [string]$BaselineDirectory,
    [string]$ResultsDirectory,
    [string]$CompilerCommand,
    [string]$ExtensionsRoot = $env:MXUI_EXTENSIONS_SOURCE_ROOT
)
$ErrorActionPreference='Stop'
if($Update -and $Suite -notin @('Baselines','Brushes')){throw 'Only -Suite Baselines or Brushes can record reference images; transition/recovery checks never update them.'}
if($CaptureComparison -and $Update){throw 'Comparison evidence requires reviewed inputs.'}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (!$ExtensionsRoot) { $ExtensionsRoot = Join-Path (Split-Path $repo -Parent) 'mxui-extensions' }
$ExtensionsRoot = [IO.Path]::GetFullPath($ExtensionsRoot)
if (!(Test-Path "$ExtensionsRoot/Source/Tests")) { throw 'Specify the mxui-extensions checkout with -ExtensionsRoot.' }

$project=Join-Path $ExtensionsRoot 'Source/Tests/Workbench.RenderComparison.Tests/Workbench.RenderComparison.Tests.csproj'
if(!$NoBuild){
    & dotnet restore $project "-p:MxuiSourceRoot=$repo" -v:q
    if($LASTEXITCODE -ne 0){throw 'GPU baseline test restore failed.'}
    $arguments=@('build',$project,"-p:MxuiSourceRoot=$repo",'-c',$Configuration,'--no-restore','--disable-build-servers','-m:1','-v:q','-p:MxuiStyleCompilerBatching=true')
    if($CompilerCommand){$arguments+="-p:DrawingStyleCompilerCommand=$CompilerCommand"}
    & dotnet @arguments
    if($LASTEXITCODE -ne 0){throw 'GPU baseline test build failed.'}
}
if(!$ResultsDirectory){$ResultsDirectory=Join-Path $repo ('Binary/test/gpu-visual/'+[DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ'))}
$ResultsDirectory=[IO.Path]::GetFullPath($ResultsDirectory)
$previousUpdate=$env:MXUI_UPDATE_GPU_VISUAL_BASELINES
$previousDirectory=$env:MXUI_GPU_VISUAL_BASELINES
$previousEvidence=$env:MXUI_GPU_VISUAL_EVIDENCE
try{
    # Verification never inherits an update flag from the caller's environment.
    $env:MXUI_UPDATE_GPU_VISUAL_BASELINES=if($Update){'1'}else{$null}
    $env:MXUI_GPU_VISUAL_BASELINES=if($BaselineDirectory){[IO.Path]::GetFullPath($BaselineDirectory)}else{$null}
    $env:MXUI_GPU_VISUAL_EVIDENCE=if($CaptureComparison){Join-Path $ResultsDirectory 'comparison'}else{$null}
    if($Update){Write-Output 'Explicit GPU baseline recording requested. Review PNG and geometry/font metadata before accepting changes.'}
    $dll=& dotnet msbuild $project "-p:MxuiSourceRoot=$repo" -nologo "-p:Configuration=$Configuration" -getProperty:TargetPath
    if($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $dll -PathType Leaf)){throw 'Missing GPU baseline test assembly.'}
    $filter=switch($Suite){
        'Baselines' {'FullyQualifiedName~GpuVisualBaselineTests.NativePixelsAndGeometryMatchReviewedBaseline|FullyQualifiedName~GpuVisualBaselineTests.NativePixelComparatorRejectsShiftBorderGapAndAlphaLoss'}
        'Transitions' {'FullyQualifiedName~GpuVisualBaselineTests.DeviceRecoveryAndDpiRoundTripsPreserveNativePixels|FullyQualifiedName~GpuVisualBaselineTests.NativeTransitionComparatorRejectsAlphaAndWidespreadDrift'}
        'Brushes' {'FullyQualifiedName~GpuVisualBaselineTests.NativeBrushPixelsMatchReviewedBaseline'}
        'All' {'FullyQualifiedName~GpuVisualBaselineTests'}
    }
    $expected=switch($Suite){'Baselines'{17};'Transitions'{9};'Brushes'{16};'All'{42}}
    & dotnet vstest $dll "/TestCaseFilter:$filter" /Logger:trx "/ResultsDirectory:$ResultsDirectory"
    if($LASTEXITCODE -ne 0){throw "GPU baseline validation failed; inspect $ResultsDirectory"}
    $file=Get-ChildItem -LiteralPath $ResultsDirectory -Filter '*.trx' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if(!$file){throw 'No GPU baseline TRX was produced.'}
    [xml]$trx=Get-Content -LiteralPath $file.FullName -Raw
    if($trx.TestRun.ResultSummary.Counters.total -ne "$expected" -or $trx.TestRun.ResultSummary.Counters.passed -ne "$expected"){
        throw "Expected all $expected cases in $Suite to pass; skipped/unselected cases are not verification."
    }
    Write-Output "GPU baseline results: $ResultsDirectory. Native texture pixels; staging readback is test-only and timings are not rendering performance."
}
finally{
    $env:MXUI_UPDATE_GPU_VISUAL_BASELINES=$previousUpdate
    $env:MXUI_GPU_VISUAL_BASELINES=$previousDirectory
    $env:MXUI_GPU_VISUAL_EVIDENCE=$previousEvidence
}
