# Each host owns build-out-of-solution.<HostName>.ps1. Throw on a failed build.
[CmdletBinding()]
param(
    [ValidateSet('Linux','Apple','Windows')]
    [string]$HostName = $(if ($IsLinux) { 'Linux' } elseif ($IsMacOS) { 'Apple' } else { 'Windows' }),
    [string]$Configuration = 'Release',
    [switch]$CheckOnly
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$manifest = Get-Content "$PSScriptRoot/build-out-of-solution.json" -Raw | ConvertFrom-Json -AsHashtable
function Get-ProjectKey([string]$Path) {
    $full = [IO.Path]::GetFullPath($Path.Replace('\','/'), $root)
    [IO.Path]::GetRelativePath($root, $full).Replace('\','/')
}
$owners = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
function Add-Owner([string]$Path, [string]$Owner) {
    $key = Get-ProjectKey $Path
    if (!$key.StartsWith('Source/', [StringComparison]::Ordinal) -or !(Test-Path -LiteralPath "$root/$key" -PathType Leaf)) {
        throw "Invalid project path in $Owner -> $Path"
    }
    if (!$owners.TryAdd($key, $Owner)) { throw "Multiple owners for $key ($($owners[$key]), $Owner)" }
}
foreach ($p in $manifest.Exclude) { Add-Owner $p 'excluded' }
foreach ($p in $manifest.Projects.Values) { Add-Owner $p 'script' }
[xml]$solution = Get-Content "$root/Microsugar.Mxui.slnx" -Raw
foreach ($p in $solution.SelectNodes('//Project[@Path]')) {
    $key = Get-ProjectKey $p.Path
    if ($key.StartsWith('Source/') -and $key.EndsWith('.csproj')) { Add-Owner $key 'solution' }
}
$missing = @(Get-ChildItem "$root/Source" -Recurse -File -Filter '*.csproj' -Force |
    ForEach-Object { Get-ProjectKey $_.FullName } |
    Where-Object { $_ -notmatch '/(bin|obj|node_modules)/' -and !$owners.ContainsKey($_) } | Sort-Object)
if ($missing.Count) { throw "Unassigned Source projects ($($missing.Count)):`n$($missing -join [Environment]::NewLine)" }
Write-Host "Source ownership OK ($($owners.Count) projects)"
if ($CheckOnly) { return }
& "$PSScriptRoot/build-out-of-solution.$HostName.ps1" -RepositoryRoot $root -Configuration $Configuration -Projects $manifest.Projects
