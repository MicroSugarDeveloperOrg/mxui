#requires -Version 7.2
<#
.SYNOPSIS
Checks the project groups in Build/Release/groups.json against the checked-in projects.
.DESCRIPTION
Every project belongs to exactly one group. A project may reference its own group and the
groups it depends on, directly or through another group. References that already broke this
rule are listed as exceptions; an exception that is no longer needed must be removed.
#>
[CmdletBinding()]
param([string]$Repository = (Join-Path $PSScriptRoot '..'))
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath($Repository)
$definition = Get-Content -LiteralPath (Join-Path $repo 'Build/Release/groups.json') -Raw | ConvertFrom-Json -AsHashtable
$problems = [Collections.Generic.List[string]]::new()

$allowed = @{}
function Get-AllowedGroups([string]$Name, [string[]]$Path = @()) {
    if ($allowed.ContainsKey($Name)) { return $allowed[$Name] }
    if (!$definition.groups.ContainsKey($Name)) { throw "Unknown project group: $Name" }
    if ($Name -in $Path) { throw "Cyclic project groups: $(($Path + $Name) -join ' -> ')" }
    $reachable = @($Name) + @($definition.groups[$Name].dependsOn | ForEach-Object { Get-AllowedGroups $_ ($Path + $Name) })
    return $allowed[$Name] = @($reachable | Select-Object -Unique)
}
foreach ($name in $definition.groups.Keys) { [void](Get-AllowedGroups $name) }
if ($allowed['foundation'].Count -ne 1) { $problems.Add('The foundation group must not depend on another group.') }

$owner = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($name in $definition.groups.Keys) {
    foreach ($project in $definition.groups[$name].projects) {
        if (!$owner.TryAdd($project, $name)) { $problems.Add("Project listed twice: $project ($($owner[$project]), $name)") }
    }
}

$tracked = @(& git -C $repo -c core.quotePath=false ls-files --cached --others --exclude-standard -- '*.csproj')
if ($LASTEXITCODE -ne 0) { throw 'Cannot list the repository projects.' }
$projects = @($tracked | Where-Object {
    $file = $_
    !@($definition.ignored | Where-Object { $file.StartsWith($_, [StringComparison]::Ordinal) }).Count -and
        (Test-Path -LiteralPath (Join-Path $repo $file))
})
foreach ($project in $projects) { if (!$owner.ContainsKey($project)) { $problems.Add("Project has no group: $project") } }
foreach ($project in $owner.Keys) { if ($project -cnotin $projects) { $problems.Add("Listed project does not exist: $project") } }

$exceptions = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($item in $definition.exceptions) {
    if (!$exceptions.Add("$($item.project) -> $($item.group)")) { $problems.Add("Exception listed twice: $($item.project) -> $($item.group)") }
}
$used = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($project in $projects | Where-Object { $owner.ContainsKey($_) }) {
    [xml]$document = Get-Content -LiteralPath (Join-Path $repo $project) -Raw
    foreach ($reference in $document.SelectNodes('//*[local-name()="ProjectReference"]/@Include')) {
        # Paths may use the project directory and properties declared in the same project.
        $value = $reference.Value
        for ($depth = 0; $depth -lt 4 -and $value.Contains('$('); $depth++) {
            $value = [regex]::Replace($value, '\$\(([A-Za-z_][A-Za-z0-9_]*)\)', {
                param($match)
                $name = $match.Groups[1].Value
                if ($name -in 'MSBuildThisFileDirectory','MSBuildProjectDirectory') { return './' }
                $declared = @($document.SelectNodes("//*[local-name()='PropertyGroup']/*[local-name()='$name']"))
                if ($declared.Count -eq 1) { return $declared[0].InnerText } else { return $match.Value }
            })
        }
        foreach ($include in $value.Split(';', [StringSplitOptions]'RemoveEmptyEntries, TrimEntries')) {
            if ($include.Contains('$(') -or $include.Contains('@(')) { $problems.Add("Reference cannot be checked: $project -> $include"); continue }
            $path = [IO.Path]::GetFullPath((Join-Path $repo (Split-Path $project) $include.Replace('\', '/')))
            $target = [IO.Path]::GetRelativePath($repo, $path).Replace('\', '/')
            if (!$owner.ContainsKey($target)) { $problems.Add("Reference to a project without a group: $project -> $target"); continue }
            if ($owner[$target] -in $allowed[$owner[$project]]) { continue }
            $key = "$project -> $($owner[$target])"
            [void]$used.Add($key)
            if (!$exceptions.Contains($key)) { $problems.Add("$($owner[$project]) must not reference $($owner[$target]): $project -> $target") }
        }
    }
}
foreach ($key in $exceptions) { if (!$used.Contains($key)) { $problems.Add("Exception is no longer needed: $key") } }

if ($problems.Count) {
    $problems | Sort-Object | ForEach-Object { Write-Host "FAIL $_" }
    throw "$($problems.Count) project group problem(s)."
}
foreach ($name in $definition.groups.Keys) { Write-Host ('{0,-16}{1,4} projects' -f $name, $definition.groups[$name].projects.Count) }
Write-Host "PASS $($projects.Count) projects in $($definition.groups.Count) groups, $($exceptions.Count) known exceptions."
