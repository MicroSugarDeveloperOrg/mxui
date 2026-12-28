#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$check = Join-Path $PSScriptRoot 'check-project-groups.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('mxui-group-tests-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path (Join-Path $root 'Build/Release') -Force | Out-Null
& git -C $root init --quiet
$passed = 0
function Project([string]$Name, [string[]]$References = @()) {
    $directory = Join-Path $root "Source/$Name"
    New-Item -ItemType Directory -Path $directory -Force | Out-Null
    $items = @($References | ForEach-Object { "<ProjectReference Include=`"..\$_\$_.csproj`" />" }) -join ''
    "<Project><ItemGroup>$items</ItemGroup></Project>" | Set-Content -LiteralPath (Join-Path $directory "$Name.csproj")
}
function Definition([scriptblock]$Change) {
    $value = @{schemaVersion=1; ignored=@('docs/'); exceptions=@(); groups=@{
        foundation=@{dependsOn=@(); projects=@('Source/Core/Core.csproj','Source/Sample/Sample.csproj')}
        ink=@{dependsOn=@('foundation'); projects=@('Source/Ink/Ink.csproj')}
        charts=@{dependsOn=@('ink'); projects=@('Source/Charts/Charts.csproj')}}}
    if ($Change) { & $Change $value }
    $value | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'Build/Release/groups.json')
}
function Accepts([string]$Name) { & $check -Repository $root *> $null; $script:passed++; Write-Host "PASS $Name" }
function Rejects([string]$Name, [string]$Expected) {
    $output = @(); $failed = $false
    try { & $check -Repository $root 6>&1 | ForEach-Object { $output += "$_" } } catch { $failed = $true; $output += $_.Exception.Message }
    if (!$failed -or ($output -join "`n") -notlike "*$Expected*") { throw "$Name did not reject as expected: $($output -join ' / ')" }
    $script:passed++; Write-Host "PASS $Name"
}
try {
    Project 'Core'; Project 'Sample' @('Core'); Project 'Ink' @('Core'); Project 'Charts' @('Core','Ink')
    Definition; Accepts 'extensions use the foundation directly and through another group'
    Project 'Sample' @('Core','Ink'); Rejects 'foundation using an extension' 'foundation must not reference ink'
    Definition { param($d) $d.exceptions = @(@{project='Source/Sample/Sample.csproj';group='ink'}) }
    Accepts 'recorded exception'
    Project 'Sample' @('Core'); Rejects 'obsolete exception' 'Exception is no longer needed'
    Definition; Project 'Ink' @('Core','Charts'); Rejects 'undeclared extension dependency' 'ink must not reference charts'
    Project 'Ink' @('Core'); Project 'Extra' @('Core'); Rejects 'project without a group' 'Project has no group: Source/Extra/Extra.csproj'
    Project 'Ink' @('Extra'); Rejects 'reference to a project without a group' 'Reference to a project without a group'
    Project 'Ink' @('Core'); Remove-Item -LiteralPath (Join-Path $root 'Source/Extra') -Recurse
    Definition { param($d) $d.groups.ink.projects += 'Source/Gone/Gone.csproj' }; Rejects 'missing project' 'Listed project does not exist'
    Definition { param($d) $d.groups.ink.projects += 'Source/Core/Core.csproj' }; Rejects 'project in two groups' 'Project listed twice'
    Definition { param($d) $d.groups.ink.dependsOn = @('charts') }; Rejects 'cyclic groups' 'Cyclic project groups'
    Definition { param($d) $d.groups.foundation.dependsOn = @('ink'); $d.groups.ink.dependsOn = @() }; Rejects 'foundation depending on an extension' 'must not depend on another group'
    Definition; '<Project><ItemGroup><ProjectReference Include="$(Other)" /></ItemGroup></Project>' | Set-Content (Join-Path $root 'Source/Ink/Ink.csproj')
    Rejects 'reference that cannot be checked' 'Reference cannot be checked'
    '<Project><PropertyGroup><Other>$(MSBuildThisFileDirectory)../Charts/Charts.csproj</Other></PropertyGroup><ItemGroup><ProjectReference Include="$(Other)" /></ItemGroup></Project>' | Set-Content (Join-Path $root 'Source/Ink/Ink.csproj')
    Rejects 'undeclared dependency through a property' 'ink must not reference charts'
} finally { Remove-Item -LiteralPath $root -Recurse -Force }
Write-Host "PASS $passed project group checks"
