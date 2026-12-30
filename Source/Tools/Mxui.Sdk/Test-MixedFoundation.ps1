# A third-party package is intentionally absent from ExtensionDependencies.props.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath("$PSScriptRoot/../../..")
$root = Join-Path ([IO.Path]::GetTempPath()) "mxui-mixed-$([guid]::NewGuid())"
. "$repo/Scripts/verification/preview-packages.ps1"
try {
    $null = New-Item -ItemType Directory "$root/feed"
    Copy-Item "$PSScriptRoot/Sdk" "$root/Sdk" -Recurse
    Write-PreviewPublishedPackages "$repo/Build/Release" "$root/Sdk/PublishedPackages.props" '1.0.0-rc.2'
    Copy-Item "$repo/Source/Core/Core/Mxui.Core.targets" $root
    Copy-Item "$root/Sdk/PublishedPackages.props.core.props" "$root/Mxui.Core.props"
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><EnableDefaultCompileItems>false</EnableDefaultCompileItems><PackageId>Mxui.Render3D</PackageId></PropertyGroup>
</Project>
'@ | Set-Content "$root/Mxui.Render3D.csproj"
    foreach ($v in '1.0.0-rc.1','1.0.0-rc.3') {
        dotnet pack "$root/Mxui.Render3D.csproj" -p:Version=$v -p:NuGetAudit=false --source "$root/feed" -o "$root/feed"
        if ($LASTEXITCODE) { throw 'Fixture pack failed.' }
    }
    $zip = [IO.Compression.ZipFile]::Open("$root/feed/Outside.1.0.0.nupkg", 'Create')
    try {
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('Outside.nuspec').Open())
        try { $writer.Write('<package><metadata><id>Outside</id><version>1.0.0</version><authors>Test</authors><description>Test</description><dependencies><dependency id="Mxui.Render3D" version="1.0.0-rc.1"/></dependencies></metadata></package>') }
        finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
    foreach ($direct in $false,$true) {
        $ref = if ($direct) { '<PackageReference Include="Mxui.Render3D" Version="1.0.0-rc.3"/>' }
        $dir = New-Item -ItemType Directory "$root/app-$direct"
        @"
<Project>
  <Import Project="../Sdk/Sdk.props"/>
  <Import Project="../Mxui.Core.props"/>
  <PropertyGroup>
    <MxuiEnableDefaultReferences>false</MxuiEnableDefaultReferences>
    <MxuiVersion>1.0.0-rc.2</MxuiVersion>
    <OutputType>Library</OutputType>
  </PropertyGroup>
  <ItemGroup><PackageReference Include="Outside" Version="1.0.0"/>$ref</ItemGroup>
  <Import Project="../Sdk/Sdk.targets"/>
  <Import Project="../Mxui.Core.targets"/>
</Project>
"@ | Set-Content "$dir/App.csproj"
        $log = dotnet build "$dir/App.csproj" -c Release -p:MxuiPlatform=GTK3 -p:NuGetAudit=false "-p:RestorePackagesPath=$root/cache" --source "$root/feed" 2>&1
        $log | Out-Host
        if ($LASTEXITCODE) { throw 'Build failed.' }
        $warning = $log -match 'MXUISDK042'
        if ($direct -and $warning) { throw 'Explicit newer reference was reported.' }
        if (!$direct -and !($warning -match 'Outside.*Mxui.Render3D.*1\.0\.0-rc\.2')) { throw 'Missing dependency and remediation.' }
    }
} finally { Remove-Item $root -Recurse -Force }
