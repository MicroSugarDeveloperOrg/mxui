# Run on Windows with a fresh scratch directory. Remove the directory after reviewing the logs.
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Version = '1.0.0-rc.4'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$sdk = Join-Path $root 'Source/Tools/Mxui.Sdk/Sdk'
$template = Join-Path $root 'Source/Tools/Mxui.Templates/content/singleproject'
$work = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$hive = Join-Path $work 'hive'
$env:NUGET_PACKAGES = Join-Path $work 'packages'
$env:DOTNET_CLI_HOME = Join-Path $work 'home'
$env:MXUI_SOURCE_ROOT = $env:MxuiSourceRoot = $null

dotnet new install $template --debug:custom-hive $hive
if ($LASTEXITCODE) { throw 'Template installation failed' }
foreach ($platform in 'winforms', 'winui') {
    $dir = Join-Path $work $platform
    dotnet new mxui.single -n MediaApp -o $dir --platform $platform --mxui-version $Version --debug:custom-hive $hive
    if ($LASTEXITCODE) { throw "Template creation failed for $platform" }
    $project = Join-Path $dir 'MediaApp.csproj'
    # Use the SDK under test without publishing it or modifying the package cache.
    $xml = (Get-Content -Raw $project) -replace '<Project Sdk="Mxui.Sdk/[^"]+">', '<Project>'
    $path = [Security.SecurityElement]::Escape($sdk)
    $xml = $xml.Replace('<Project>', "<Project><Import Project=""$path/Sdk.props"" />").Replace('</Project>', "<Import Project=""$path/Sdk.targets"" /></Project>")
    $argsForRestore = @('restore', $project, '-p:Configuration=Release', "-p:MxuiCompilerVersion=$Version")
    if ($platform -eq 'winforms') {
        Set-Content $project $xml
        dotnet @argsForRestore
        if ($LASTEXITCODE) { throw 'Default WinForms without Media failed' }
        $media = '<ItemGroup><PackageReference Include="Mxui.WinForms.Media" Version="$(MxuiVersion)" /></ItemGroup>'
        Set-Content $project ($xml.Replace('</PropertyGroup>', "</PropertyGroup>$media"))
        foreach ($tfm in 'net10.0', 'net11.0') {
            $log = dotnet @argsForRestore "-p:MxuiTargetFramework=$tfm" 2>&1 | Out-String
            $log | Set-Content (Join-Path $work "$tfm.log")
            if (!$LASTEXITCODE -or $log -notmatch 'MXUISDK042' -or $log -match 'NU1202' -or
                !$log.Contains('Mxui.WinForms.Media') -or !$log.Contains("<TargetFramework>$tfm-windows10.0.19041.0</TargetFramework>")) {
                throw "Missing restore diagnostic for $tfm. $log"
            }
        }
        # No unpublished packages are needed to check the new bridge's restore graph.
        foreach ($tfm in 'net10.0', 'net11.0') {
            dotnet msbuild $project -t:CollectPackageReferences "-p:MxuiTargetFramework=$tfm" -p:MxuiVersion=1.0.0-rc.4
            if ($LASTEXITCODE) { throw "Native WinForms Media was blocked on $tfm" }
        }
        $xml = $xml.Replace('</PropertyGroup>', "<TargetFramework>net10.0-windows10.0.19041.0</TargetFramework></PropertyGroup>$media")
    } else {
        $xml = $xml.Replace('</PropertyGroup>', '</PropertyGroup><ItemGroup><PackageReference Include="Mxui.WinUI.Media" Version="$(MxuiVersion)" /></ItemGroup>')
    }
    Set-Content $project $xml
    dotnet @argsForRestore
    if ($LASTEXITCODE) { throw "Media restore failed for $platform" }
    dotnet build $project -c Release --no-restore "-p:MxuiCompilerVersion=$Version"
    if ($LASTEXITCODE) { throw "Media build failed for $platform" }
}
