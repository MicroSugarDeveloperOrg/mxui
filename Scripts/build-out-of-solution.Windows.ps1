[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$RepositoryRoot,
    [Parameter(Mandatory)][string]$Configuration,
    [Parameter(Mandatory)][System.Collections.IDictionary]$Projects
)
$ErrorActionPreference = 'Stop'
# Apple and Android probes are built by their hosts. Windows owns the Windows platforms of the single project.
foreach ($platform in 'WinForms','WinUI') {
    & dotnet build (Join-Path $RepositoryRoot $Projects['SingleProject']) -c $Configuration "-p:MxuiPlatform=$platform"
    if ($LASTEXITCODE) { throw "SingleProject ($platform) failed with $LASTEXITCODE" }
}
