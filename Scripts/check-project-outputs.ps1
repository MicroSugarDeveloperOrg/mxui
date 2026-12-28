# The repository layout and .vs/Intermediate both use MSBuildProjectName.
# Reject aliases even on case-sensitive hosts, before any build can overwrite files.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$projects = & git -C $root ls-files -- 'Source/*.csproj' 'Tasks/*.csproj'
if ($LASTEXITCODE) { throw 'Cannot enumerate projects' }
$names = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($project in $projects) {
    if ($project.StartsWith('Source/Tools/Mxui.Templates/content/')) { continue }
    $name = [IO.Path]::GetFileNameWithoutExtension($project)
    if (!$names.TryAdd($name, $project)) { throw "Shared output name $name in $project and $($names[$name])" }
}
Write-Host "$($names.Count) distinct project output names"
