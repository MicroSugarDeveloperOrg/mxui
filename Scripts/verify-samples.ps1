param([string]$Configuration = 'Debug', [string]$CheckerCommand = '')
$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repository 'Source/Tools/Mxui.SampleBoundary.Check/Mxui.SampleBoundary.Check.csproj'
$draw = Join-Path $repository 'Source/Core/DrawControls/DrawControls.csproj'
$referenceDirectory = & dotnet msbuild $draw -nologo "-p:Configuration=$Configuration" -getProperty:TargetDir
if ($LASTEXITCODE) { exit $LASTEXITCODE }
if ($CheckerCommand -eq '') {
    dotnet build $project -c $Configuration --nologo -v:q
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $target = dotnet msbuild $project -p:Configuration=$Configuration -getProperty:TargetPath -nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    & dotnet $target --repository (Join-Path $repository 'Source/Samples') $referenceDirectory
}
else {
    & dotnet $CheckerCommand --repository (Join-Path $repository 'Source/Samples') $referenceDirectory
}
exit $LASTEXITCODE
