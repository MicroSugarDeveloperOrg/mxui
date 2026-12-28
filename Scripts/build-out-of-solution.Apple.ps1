[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$Configuration,
    [Parameter(Mandatory)][System.Collections.IDictionary]$Projects
)
$ErrorActionPreference = 'Stop'
function Build-AppleProject([string]$Path, [string[]]$Options = @()) {
    & dotnet build (Join-Path $RepositoryRoot $Path) -c $Configuration -m:1 @Options
    if ($LASTEXITCODE) { throw "Apple build failed: $Path $Options" }
}

foreach ($platform in 'macOS','iOS') {
    $rid = if ($platform -eq 'iOS') { 'iossimulator' } else { 'osx' }
    $arch = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    $bridge = "Source/Bridges/Mxui.$platform/Mxui.$platform.csproj"
    Build-AppleProject $bridge
    # Ask the selected SDK for the actual reference pack and project output.
    $info = & dotnet msbuild (Join-Path $RepositoryRoot $bridge) "-p:Configuration=$Configuration" -t:ResolveReferences -getProperty:TargetPath -getItem:ReferencePath
    if ($LASTEXITCODE) { throw "Cannot resolve $platform references" }
    $resolved = ($info -join [Environment]::NewLine) | ConvertFrom-Json
    $ref = @($resolved.Items.ReferencePath.Identity | Where-Object { (Split-Path $_ -Leaf) -eq "Microsoft.$platform.dll" })
    if ($ref.Count -ne 1) { throw "Expected a single Microsoft.$platform reference" }
    $options = @("-p:PlatformKind=$platform", "-p:PlatformReferenceDirectory=$(Split-Path $ref[0])",
        "-p:BridgeAssemblyPath=$($resolved.Properties.TargetPath)")
    foreach ($name in 'AppleSoftwareBridgeProbe','Render.Metal.PlatformProbes','SkiaBridgeProbe','SkiaSampleProbe') {
        Build-AppleProject $Projects[$name] $options
    }
    foreach ($suffix in 'Vulkan','Vulkan.Metal','Vulkan.Skia') {
        $name = "Mxui.$platform.Render3D.$suffix"
        $project = "Source/Bridges/$name/$name.csproj"
        Build-AppleProject $project
        $dll = & dotnet msbuild (Join-Path $RepositoryRoot $project) "-p:Configuration=$Configuration" -getProperty:TargetPath
        if ($LASTEXITCODE -or !(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Missing $name output" }
        $options += "-p:Apple$($suffix.Replace('.',''))AssemblyPath=$dll"
    }
    Build-AppleProject $Projects['Render3D.PlatformProbes'] $options
    Build-AppleProject $Projects['SingleProject'] @("-p:MxuiPlatform=$platform", '-r', "$rid-$arch")
}
