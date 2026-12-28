#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SealedDirectory,
    [Parameter(Mandatory)][string[]]$Project,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Version
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'verification/preview-batch.ps1')

$manifest = Get-Content -LiteralPath (Join-Path $SealedDirectory 'materials/candidate.json') -Raw |
    ConvertFrom-Json -AsHashtable
$feed = (Resolve-Path -LiteralPath (Join-Path $SealedDirectory 'feed')).ProviderPath
$files = @(Get-PreviewFeedFiles $feed)
if ($manifest.schemaVersion -ne 2 -or
    $manifest.feedSha256 -ne (Get-PreviewFeedHash $manifest.packages) -or
    $manifest.feedSha256 -ne (Get-PreviewFeedHash $files)) {
    throw 'The local Feed does not match the sealed candidate manifest.'
}
$mxuiVersion = $manifest.version
if (-not $Version) { $Version = $mxuiVersion }
foreach ($value in $mxuiVersion, $Version) {
    if ($value -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$') {
        throw "Use an exact package version: $value"
    }
}

$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a fresh compatibility package output directory.' }
$null = New-Item -ItemType Directory -Path $output
$cache = Join-Path $output '.packages'
$config = Join-Path $output 'NuGet.Config'
$escapedFeed = [Security.SecurityElement]::Escape($feed)
@"
<configuration>
  <packageSources>
    <clear />
    <add key="sealed" value="$escapedFeed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="sealed">
      <package pattern="Mxui.*" />
      <package pattern="MicroSugar.Mxui.Drawing.Style.Compiler" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
"@ | Set-Content -LiteralPath $config -Encoding utf8NoBOM

$properties = @("-p:Version=$Version", "-p:MxuiVersion=$mxuiVersion", '-p:MxuiSourceRoot=', '-p:EnableWindowsTargeting=true')
$originalCache = $env:NUGET_PACKAGES
$env:NUGET_PACKAGES = $cache
try {
    foreach ($path in $Project) {
        $file = (Resolve-Path -LiteralPath $path).ProviderPath
        dotnet restore $file --configfile $config @properties -p:Configuration=Release
        if ($LASTEXITCODE) { throw "Compatibility restore failed: $file" }
        dotnet pack $file --configuration Release --no-restore --output $output @properties
        if ($LASTEXITCODE) { throw "Compatibility pack failed: $file" }
    }
} finally {
    $env:NUGET_PACKAGES = $originalCache
}

$packages = @(Get-ChildItem -LiteralPath $output -Filter '*.nupkg' -File)
if (-not $packages.Count) { throw 'No compatibility packages were produced.' }
$summary = foreach ($package in $packages) {
    $zip = [IO.Compression.ZipFile]::OpenRead($package.FullName)
    try {
        $specs = @($zip.Entries | Where-Object Name -Like '*.nuspec')
        if ($specs.Count -ne 1) { throw "Expected one .nuspec in $($package.Name)" }
        $entry = $specs[0]
        $reader = [IO.StreamReader]::new($entry.Open())
        try { [xml]$nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
        if ($nuspec.package.metadata.version -ne $Version) { throw "Wrong package version: $($package.Name)" }
        $dependencies = foreach ($dependency in $nuspec.SelectNodes("//*[local-name()='dependency' and starts-with(@id, 'Mxui.')]")) {
            $expected = if ($dependency.id -match '^Mxui\.(Composition|Interactivity)(\.|$)') { $Version } else { $mxuiVersion }
            if ($dependency.version -notin @($expected, "[$expected]", "[$expected, )", "[$expected,)")) {
                throw "Wrong dependency version in $($package.Name): $($dependency.id) $($dependency.version), expected $expected"
            }
            @{ id=$dependency.id; version=$dependency.version }
        }
        @{ package=$package.Name; dependencies=@($dependencies); sha256=(Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    } finally { $zip.Dispose() }
}
@{
    sourceCommit=$manifest.sourceCommit; feedSha256=$manifest.feedSha256
    mxuiVersion=$mxuiVersion; version=$Version; packages=@($summary)
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'compatibility-versions.json') -Encoding utf8NoBOM
