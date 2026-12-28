#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Packages,
    [string] $Baseline = (Join-Path $PSScriptRoot '../Build/Release/public-api'),
    [ValidateSet('check','write','registered')][string] $Mode = 'check'
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $Packages).ProviderPath
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Baseline)
if ($Mode -ne 'write' -and !(Test-Path -LiteralPath $target -PathType Container)) {
    throw "Missing public API directory: $target"
}
Push-Location $PSScriptRoot
try {
    & dotnet run --project "$PSScriptRoot/PublicApi/PublicApi.csproj" -c Release --no-launch-profile -- $Mode $source $target | Out-Host
    if ($LASTEXITCODE -eq 3) { throw "API inventory mismatch in $source" }
    if ($LASTEXITCODE) { throw "Public API $Mode failed for $source ($LASTEXITCODE)." }
} finally { Pop-Location }
