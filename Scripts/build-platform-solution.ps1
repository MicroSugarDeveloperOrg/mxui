#requires -Version 7.2
# The .slnx is authoritative. Keep the three release projections together.
[CmdletBinding()]
param(
    [ValidateSet('Windows','Linux','Apple')]
    [string]$HostName = $(if ($IsLinux) { 'Linux' } elseif ($IsMacOS) { 'Apple' } else { 'Windows' }),
    [switch]$CheckOnly,
    [string]$Configuration = 'Release',
    [ValidateRange(1,64)][int]$Jobs = 2
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
[xml]$solution = Get-Content "$root/Microsugar.Mxui.slnx" -Raw
# These transitively invoke Windows SDK MakePri even without WinUI in the name.
$pri = @('Workbench.RenderComparison.Tests')
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($project in @($solution.SelectNodes('//Project[@Path]'))) {
    $path = $project.GetAttribute('Path').Replace('\','/')
    if (!$seen.Add($path) -or !(Test-Path -LiteralPath "$root/$path" -PathType Leaf)) {
        throw "Duplicate or missing project: $path"
    }
    if ($path.EndsWith('.shproj')) { continue }
    $name = [IO.Path]::GetFileNameWithoutExtension($path)
    $windowsOnly = $name -match '(^|\.)(WinUI|Win2D)(\.|$)' -or $name -in $pri
    $macOnly = $name -match '(^|\.)(macOS|Apple)(\.|$)'
    # Keep the platform-neutral contract tests on Linux. Windows also builds iOS targets.
    $apple = $macOnly -or $name -match '(^|\.)iOS(\.|$)'
    $linuxExcluded = $windowsOnly -or ($apple -and $name -notin 'macOS.ContractTests','iOS.ContractTests')
    if (($HostName -eq 'Windows' -and $macOnly) -or
        ($HostName -eq 'Linux' -and $linuxExcluded) -or
        ($HostName -eq 'Apple' -and $windowsOnly)) {
        [void]$project.ParentNode.RemoveChild($project)
    }
}
$selected = $solution.SelectNodes('//Project[@Path]')
Write-Host "$HostName $($selected.Count)/$($seen.Count) solution entries"
if ($CheckOnly) {
    $selected | ForEach-Object { $_.GetAttribute('Path') }
    return
}
# Preserve relative paths and never overwrite a developer's solution.
$file = Join-Path $root "Microsugar.Mxui.$HostName.$([guid]::NewGuid().ToString('N')).slnx"
try {
    $solution.Save($file)
    & dotnet build $file -c $Configuration "-m:$Jobs" -nodeReuse:false
    if ($LASTEXITCODE) { throw "$HostName solution build failed ($LASTEXITCODE)" }
} finally {
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
}
