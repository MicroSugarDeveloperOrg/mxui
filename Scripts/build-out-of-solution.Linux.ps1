[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$Configuration,
    [Parameter(Mandatory)][System.Collections.IDictionary]$Projects
)
$ErrorActionPreference = 'Stop'
function Build-Probe([string]$Key, [string]$Platform, [string[]]$Properties) {
    # Run from the host SDK selection directory, including its global.json.
    $dotnet = [Environment]::GetEnvironmentVariable("MXUI_${Platform}_DOTNET")
    $oldRoot = $env:DOTNET_ROOT
    $oldPath = $env:PATH
    $path = Join-Path $RepositoryRoot $Projects[$Key]
    try {
        if ($dotnet) {
            # Targets can start nested dotnet processes (for example the Wasm scan worker).
            $env:DOTNET_ROOT = Split-Path -Parent (Resolve-Path -LiteralPath $dotnet).Path
            $env:PATH = $env:DOTNET_ROOT + [IO.Path]::PathSeparator + $oldPath
        }
        & dotnet build $path -c $Configuration @Properties
        if ($LASTEXITCODE) { throw "$Key ($Platform) failed with $LASTEXITCODE" }
    } finally {
        $env:DOTNET_ROOT = $oldRoot
        $env:PATH = $oldPath
    }
}
Build-Probe 'Render3D.PlatformProbes' Android @('-p:PlatformKind=Android', '-p:UseAndroidWorkload=true')
foreach ($platform in 'GTK3','GTK4','Android','Wasm') {
    Build-Probe SingleProject $platform @("-p:MxuiPlatform=$platform")
}
