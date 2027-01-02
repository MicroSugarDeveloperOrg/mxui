# Restore against the actual GTK release packages. The supplied source may be an offline mirror.
param([Parameter(Mandatory)][string]$Source, [string]$Version='1.0.0-rc.6')
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) "mxui-transitive-$([guid]::NewGuid())"
$release = Join-Path $PSScriptRoot '../../../Build/Release'
. "$PSScriptRoot/../../../Scripts/verification/preview-packages.ps1"
try {
    $null = New-Item -ItemType Directory $root
    Copy-Item "$PSScriptRoot/Sdk" "$root/Sdk" -Recurse
    Write-PreviewPublishedPackages $release "$root/Sdk/PublishedPackages.props" $Version
    $batch = Get-ChildItem $release -Filter '*-current.json' | ForEach-Object {
        Get-Content $_ -Raw | ConvertFrom-Json
    } | Where-Object packageVersion -eq $Version
    $failures = @()
    foreach ($backend in 'SkiaGpu','Vulkan') {
        $mode = $backend -eq 'Vulkan' ? 'NativeGpu' : 'SkiaGpu'
        $app = "$root/$backend/App.csproj"
        $null = New-Item -ItemType Directory "$root/$backend"
        @"
<Project>
  <Import Project="../Sdk/Sdk.props" />
  <PropertyGroup>
    <MxuiVersion>$Version</MxuiVersion>
    <MxuiCompilerVersion>$Version</MxuiCompilerVersion>
    <MxuiRenderMode>$mode</MxuiRenderMode>
    <MxuiEnableVulkan>$($backend -eq 'Vulkan')</MxuiEnableVulkan>
  </PropertyGroup>
  <Import Project="../Sdk/Sdk.targets" />
</Project>
"@ | Set-Content $app
        dotnet restore $app --source $Source -p:MxuiPlatform=GTK3 "-p:MxuiRenderMode=$mode" -p:Configuration=Release -p:NuGetAudit=false -warnaserror
        if ($LASTEXITCODE) { throw "Restore failed for $backend." }
        $assets = Get-ChildItem "$root/$backend" -Recurse -Filter project.assets.json
        $libs = (Get-Content $assets.FullName -Raw | ConvertFrom-Json -AsHashtable).libraries.Keys
        $bridge = $backend -eq 'Vulkan' ? 'Mxui.GTK.Render3D.Vulkan' : 'Mxui.GTK.Render.Skia'
        if ($libs -notcontains "$bridge/$($batch.extensionsVersion)") { throw "Missing $bridge." }
        Write-Host "$backend $($libs -like 'Mxui.*' -join ', ')"
        foreach ($key in $libs) {
            $id, $actual = $key.Split('/')
            $entry = $batch.packages | Where-Object id -eq $id
            if ($entry -and !$entry.versionProperty -and $actual -ne ($entry.version ?? $Version)) {
                $failures += "$backend $key"
            }
        }
    }
    if ($failures) { throw "Mixed foundation versions: $($failures -join ', ')" }
} finally {
    if (Test-Path $root) { Remove-Item $root -Recurse -Force }
}
